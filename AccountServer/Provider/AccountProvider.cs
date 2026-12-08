using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;
using DFCommonLib.Utils;
using DFCommonLib.Logger;
using DFCommonLib.Config;
using DFCommonLib.HttpApi;

using DarkFactor.MailClient;

using AccountCommon.SharedModel;
using AccountServer.Model;
using AccountServer.Repository;

namespace AccountServer.Provider
{
    public interface IAccountProvider
    {
        string PingServer();
        AccountData LoginAccount(LoginData accountData);
        // Like LoginAccount, but only succeeds for accounts with the Admin flag.
        AccountData LoginAdmin(LoginData accountData);
        AccountData LoginToken(LoginTokenData accountData);
        AccountData LoginGameCenter(LoginGameCenterData accountData);
        AccountData CreateAccount(CreateAccountData createAccountData);
        ReturnData ResetPasswordWithEmail(string emailAddress);
        ReturnData ResetPasswordWithCode(string emailAddress, string code);
        ReturnData ResetPasswordWithToken(string token, string password );

        // Admin functions (AccountWeb). The caller must check the OAuth2 client first.
        bool IsAdminClient(IEnumerable<string> audiences);
        AdminUserListData AdminSearchUsers(string query, uint flags);
        AdminUserData AdminGetUser(uint accountId);
        AdminUserData AdminUpdateUser(AdminUpdateUserData data);
        AdminUserData AdminSetPassword(AdminSetPasswordData data);
    }

    public class AccountProvider : IAccountProvider
    {
        IAccountRepository _repository;
        IAccountSessionProvider _session;
        IMailClient _mailClient;
        IDFLogger<AccountProvider> _logger;
        AccountConfig _accountConfig;
        IHttpContextAccessor _httpContextAccessor;

        public AccountProvider(IAccountRepository repository,
                                IAccountSessionProvider session,
                                IMailClient mailClient,
                                IConfigurationHelper configurationHelper,
                                IDFLogger<AccountProvider> logger,
                                IHttpContextAccessor httpContextAccessor = null)
        {
            _httpContextAccessor = httpContextAccessor;
            _repository = repository;
            _session = session;
            _mailClient = mailClient;
            _logger = logger;

            _accountConfig = configurationHelper.Settings as AccountConfig;
            if (_accountConfig != null && _accountConfig.mailServer != null)
            {
                _mailClient.SetEndpoint(_accountConfig.mailServer.ServerAddress);
            }
        }

        public string PingServer()
        {
            _logger.LogDebug("PING-PONG");
            return "PONG";
        }

        public AccountData CreateAccount(CreateAccountData createAccountData)
        {
            if ( createAccountData == null )
            {
                return AccountData.Error(AccountData.ErrorCode.ErrorInData);
            }

            // Verify nickname
            var nicknameStatus = VerifyNickname(createAccountData.nickname);
            if ( nicknameStatus != AccountData.ErrorCode.OK )
            {
                return AccountData.Error(nicknameStatus);
            }

            // Verify username
            var usernameStatus = VerifyUsername(createAccountData.username);
            if ( usernameStatus != AccountData.ErrorCode.OK )
            {
                return AccountData.Error(usernameStatus);
            }

            // Nickname and username cannot be equal
            if (createAccountData.nickname == createAccountData.username)
            {
                return AccountData.Error(AccountData.ErrorCode.NicknameAndUsernameEqual);
            }

            // Verify password
            var plainPassword = DFCrypt.DecryptInput(createAccountData.password);
            var passwordStatus = VerifyPassword(plainPassword);
            if ( passwordStatus != AccountData.ErrorCode.OK )
            {
                return AccountData.Error(passwordStatus);
            }

            // Zero email if needed
            createAccountData.email = VerifyEmail(createAccountData.email);

            var salt = generateSalt();
            createAccountData.password = generateHash(plainPassword, salt);
            var internalAccount = _repository.CreateAccount(createAccountData, salt, AccountLoginType.DarkFactor);

            // Create logintoken
            if ( internalAccount != null )
            {
                string token = CreateToken(internalAccount.id );
                return new AccountData( internalAccount.id, internalAccount.nickname, token, internalAccount.flags );
            }

            return AccountData.Error(AccountData.ErrorCode.ErrorInData);
        }

        public AccountData LoginAccount(LoginData loginData)
        {
            return LoginWithPassword(loginData, "account", requireAdmin: false);
        }

        public AccountData LoginAdmin(LoginData loginData)
        {
            return LoginWithPassword(loginData, "admin", requireAdmin: true);
        }

        // Username/password login. The password is checked before the flags, so a caller without the
        // right password cannot find out whether an account is blocked or an admin.
        private AccountData LoginWithPassword(LoginData loginData, string kind, bool requireAdmin)
        {
            var logName = ForLog(loginData?.username);
            if (loginData == null || string.IsNullOrEmpty(loginData.username) || string.IsNullOrEmpty(loginData.password))
            {
                _logger.LogWarning($"Login failed ({kind}) for '{logName}' from {RemoteIp()}: invalid data");
                return AccountData.Error(AccountData.ErrorCode.ErrorInData);
            }

            InternalAccountData accountData = _repository.GetAccountWithUsername(loginData.username);
            if ( accountData == null )
            {
                _logger.LogWarning($"Login failed ({kind}) for '{logName}' from {RemoteIp()}: user does not exist");
                return AccountData.Error( AccountData.ErrorCode.UserDoesNotExist);
            }

            var plainPassword = DFCrypt.DecryptInput(loginData.password);
            string encryptedPassword = generateHash(plainPassword, accountData.salt);
            if ( accountData.password != encryptedPassword )
            {
                _logger.LogWarning($"Login failed ({kind}) for '{logName}' (account {accountData.id}) from {RemoteIp()}: wrong password");
                return AccountData.Error( AccountData.ErrorCode.WrongPassword);
            }

            var refused = RefuseLogin(accountData, kind, requireAdmin);
            if ( refused != null )
            {
                return refused;
            }

            _repository.UpdateLastLogin(accountData.id);
            string token = CreateToken(accountData.id);
            _logger.LogInfo($"Login succeeded ({kind}) for '{logName}' (account {accountData.id}) from {RemoteIp()}");
            return new AccountData(accountData.id, accountData.nickname, token, accountData.flags);
        }

        // Returns an error if the flags of an (authenticated) account do not allow this login, otherwise null.
        private AccountData RefuseLogin(InternalAccountData accountData, string kind, bool requireAdmin = false)
        {
            var flags = (UserFlags)accountData.flags;
            if ( flags.HasFlag(UserFlags.Blocked) )
            {
                _logger.LogWarning($"Login failed ({kind}) for account {accountData.id} from {RemoteIp()}: account is blocked");
                return AccountData.Error(AccountData.ErrorCode.UserBlocked);
            }
            if ( flags.HasFlag(UserFlags.MustChangePassword) )
            {
                _logger.LogWarning($"Login failed ({kind}) for account {accountData.id} from {RemoteIp()}: account must change password");
                return AccountData.Error(AccountData.ErrorCode.MustChangePassword);
            }
            if ( requireAdmin && !flags.HasFlag(UserFlags.Admin) )
            {
                _logger.LogWarning($"Login failed ({kind}) for account {accountData.id} from {RemoteIp()}: account is not an admin");
                return AccountData.Error(AccountData.ErrorCode.NotAdmin);
            }
            return null;
        }

        public AccountData LoginToken(LoginTokenData loginTokenData)
        {
            if ( loginTokenData!= null && !string.IsNullOrEmpty(loginTokenData.token) )
            {
                var accountData = _repository.GetAccountWithToken(loginTokenData.token);
                if ( accountData != null )
                {
                    var refused = RefuseLogin(accountData, "token");
                    if ( refused != null )
                    {
                        return refused;
                    }

                    _repository.UpdateLastLogin(accountData.id);
                    string token = CreateToken(accountData.id);
                    _logger.LogInfo($"Login succeeded (token) for account {accountData.id} from {RemoteIp()}");
                    return new AccountData( accountData.id, accountData.nickname, token, accountData.flags);
                }
            }
            _logger.LogWarning($"Login failed (token) from {RemoteIp()}: invalid, expired or missing token");
            return AccountData.Error( AccountData.ErrorCode.UserDoesNotExist);
        }

        public AccountData LoginGameCenter(LoginGameCenterData loginData)
        {
            if (loginData == null || string.IsNullOrWhiteSpace(loginData.username) || string.IsNullOrWhiteSpace(loginData.nickname) || string.IsNullOrWhiteSpace(loginData.password))
            {
                _logger.LogWarning($"Login failed (gamecenter) for '{ForLog(loginData?.username)}' from {RemoteIp()}: invalid data");
                return AccountData.Error(AccountData.ErrorCode.ErrorInData);
            }

            // If the user already exists, we can log them in
            InternalAccountData accountData = _repository.GetAccountWithUsername(loginData.username);
            if (accountData != null)
            {
                var refused = RefuseLogin(accountData, "gamecenter");
                if ( refused != null )
                {
                    return refused;
                }

                _repository.UpdateLastLogin(accountData.id);
                string token = CreateToken(accountData.id);
                _logger.LogInfo($"Login succeeded (gamecenter) for '{ForLog(loginData.username)}' (account {accountData.id}) from {RemoteIp()}");
                return new AccountData(accountData.id, accountData.nickname, token, accountData.flags);
            }

            // If the user does not exist, we create a new account
            var createAccountData = new CreateAccountData
            {
                nickname = loginData.nickname,
                username = loginData.username,
                password = DFCrypt.DecryptInput(loginData.password),
                email = "",
            };

            var salt = generateSalt();
            createAccountData.password = generateHash(createAccountData.password, salt);
            var internalAccount = _repository.CreateAccount(createAccountData, salt, AccountLoginType.GameCenter);

            // Create logintoken
            if ( internalAccount != null )
            {
                string token = CreateToken(internalAccount.id );
                _logger.LogInfo($"Login succeeded (gamecenter, new account) for '{ForLog(loginData.username)}' (account {internalAccount.id}) from {RemoteIp()}");
                return new AccountData( internalAccount.id, internalAccount.nickname, token, internalAccount.flags );
            }

            _logger.LogWarning($"Login failed (gamecenter) for '{ForLog(loginData.username)}' from {RemoteIp()}: account creation failed");
            return AccountData.Error(AccountData.ErrorCode.ErrorInData);
        }

        private string RemoteIp()
        {
            return _httpContextAccessor?.HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "unknown";
        }

        // Username is user input: drop control characters so it cannot forge log lines.
        private static string ForLog(string username)
        {
            if (string.IsNullOrEmpty(username)) return "";
            var clean = new string(username.Where(c => !char.IsControl(c)).ToArray());
            return clean.Length > 100 ? clean.Substring(0, 100) : clean;
        }

        public ReturnData ResetPasswordWithEmail(string emailAddress)
        {
            var vEmail = VerifyEmail(emailAddress);
            if (!string.IsNullOrEmpty(vEmail))
            {
                InternalAccountData accountData = _repository.GetAccountWithEmail(emailAddress);
                if (accountData != null)
                {
                    var twoFactorCode = GenerateCode();
                    var mailServerConfig = _accountConfig.mailServer;

                    _session.SetAccountId(accountData.id);
                    _session.SetAccountCode(twoFactorCode);

                    var content = String.Format(mailServerConfig.EmailBody, twoFactorCode, accountData.username);

                    _logger.LogInfo(content);

                    EmailMessage message = new EmailMessage()
                    {
                        Subject = mailServerConfig.EmailSubject,
                        Content = content
                    };

                    message.AddSender(mailServerConfig.SenderName, mailServerConfig.SenderEmail);
                    message.AddReceiver(accountData.nickname, accountData.email);

                    // THOR: Disabled mail server until we get the mail sending to work
                    //       This means I can only change password by finding code in the logs
                    //var webAPIData = _mailClient.SendEmail(message).Result;
                    //if ( webAPIData.errorCode == WebAPIData.CODE_OK )
                    //{
                    return ReturnData.OKMessage();
                    //}
                    //var msg = String.Format("{0}:{1}", webAPIData.errorCode, webAPIData.message);
                    //return new ReturnData(ReturnData.ReturnCode.FailWithMailServer, msg);
                }
                return ReturnData.OKMessage("Unknown user with email" + emailAddress);
            }

            return ReturnData.ErrorMessage(ReturnData.ReturnCode.NotValidEmail);
        }

        public ReturnData ResetPasswordWithCode(string code, string emailAddress)
        {
            var sessionCode = _session.GetAccountCode();
            if ( sessionCode != code || sessionCode == null )
            {
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.SessionTimedOut);
            }

            var token = GenerateToken();
            _session.SetAccountToken(token);
            return ReturnData.OKMessage(token);
        }

        public ReturnData ResetPasswordWithToken(string token, string password)
        {
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(password))
            {
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.UserDoesNotExist);
            }

            var accountId = _session.GetAccountId();
            if ( accountId == 0 )
            {
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.SessionTimedOut);
            }

            var sessionToken = _session.GetAccountToken();
            if ( sessionToken != token )
            {
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.SessionTimedOut);
            }

            var plainPassword = DFCrypt.DecryptInput(password);

            // Verify passwordrules
            var passwordCode = VerifyPassword(plainPassword);
            if ( passwordCode != AccountData.ErrorCode.OK )
            {
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.UserDoesNotExist );
            }   

            InternalAccountData accountData = _repository.GetAccountWithId(accountId);
            if ( accountData == null )
            {
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.SessionTimedOut);
            }

            var hashedPassword = generateHash(plainPassword, accountData.salt);

            // Set new password and clear the MustChangePassword flag (if set) as one unit:
            // if clearing the flag fails, restore the previous password so the account is
            // never left with a new password but still flagged.
            _repository.SetNewPassword(accountId, hashedPassword);
            try
            {
                _repository.ClearFlag(accountId, (uint)UserFlags.MustChangePassword);
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"Password reset for account {accountId} failed while clearing MustChangePassword, restoring previous password: {ex.Message}");
                _repository.SetNewPassword(accountId, accountData.password);
                return ReturnData.ErrorMessage( ReturnData.ReturnCode.ErrorInData );
            }

            // Drop saved login tokens so sessions from before the reset can't be reused
            _repository.DeleteTokens(accountId);

            return ReturnData.OKMessage();
        }

        private const int AdminSearchLimit = 50;

        public bool IsAdminClient(IEnumerable<string> audiences)
        {
            IEnumerable<string> allowed = _accountConfig?.AdminClients ?? (IEnumerable<string>)AccountConfig.DefaultAdminClients;
            foreach (var audience in audiences)
            {
                foreach (var client in allowed)
                {
                    if (string.Equals(audience, client, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public AdminUserListData AdminSearchUsers(string query, uint flags)
        {
            if ((flags & ~(uint)UserFlags.All) != 0)
            {
                return AdminUserListData.Error(AccountData.ErrorCode.ErrorInData);
            }
            return new AdminUserListData { users = _repository.SearchAccounts(query ?? "", flags, AdminSearchLimit) };
        }

        public AdminUserData AdminGetUser(uint accountId)
        {
            return _repository.GetAdminAccount(accountId) ?? AdminUserData.Error(AccountData.ErrorCode.UserDoesNotExist);
        }

        public AdminUserData AdminUpdateUser(AdminUpdateUserData data)
        {
            if (data == null)
            {
                return AdminUserData.Error(AccountData.ErrorCode.ErrorInData);
            }

            var account = _repository.GetAdminAccount(data.id);
            if (account == null)
            {
                return AdminUserData.Error(AccountData.ErrorCode.UserDoesNotExist);
            }

            var nickname = data.nickname?.Trim() ?? "";
            if (nickname != account.nickname)
            {
                // Same rules as CreateAccount (also rejects a nickname another account already has).
                var nicknameStatus = VerifyNickname(nickname);
                if (nicknameStatus != AccountData.ErrorCode.OK)
                {
                    return AdminUserData.Error(nicknameStatus);
                }
                if (nickname == account.username)
                {
                    return AdminUserData.Error(AccountData.ErrorCode.NicknameAndUsernameEqual);
                }
            }

            var flags = data.flags ?? account.flags;
            if ((flags & ~(uint)UserFlags.All) != 0)
            {
                return AdminUserData.Error(AccountData.ErrorCode.ErrorInData);
            }

            _repository.UpdateAccount(account.id, nickname, VerifyEmail(data.email?.Trim()), flags);
            _logger.LogInfo($"Admin updated account {account.id}");
            return _repository.GetAdminAccount(account.id);
        }

        public AdminUserData AdminSetPassword(AdminSetPasswordData data)
        {
            if (data == null || string.IsNullOrEmpty(data.password))
            {
                return AdminUserData.Error(AccountData.ErrorCode.ErrorInData);
            }

            var account = _repository.GetAdminAccount(data.id);
            if (account == null)
            {
                return AdminUserData.Error(AccountData.ErrorCode.UserDoesNotExist);
            }

            var plainPassword = DFCrypt.DecryptInput(data.password);
            var passwordStatus = VerifyPassword(plainPassword);
            if (passwordStatus != AccountData.ErrorCode.OK)
            {
                return AdminUserData.Error(passwordStatus);
            }

            // Fresh salt with the new password, and drop saved login tokens so devices that stayed
            // logged in with the old password have to sign in again.
            var salt = generateSalt();
            _repository.SetPasswordAndSalt(account.id, generateHash(plainPassword, salt), salt);
            _repository.DeleteTokens(account.id);
            _logger.LogInfo($"Admin set a new password for account {account.id}");
            return account;
        }

        private string GenerateCode()
        {
           //Random rnd = new Random();
            //int randomNumber  = rnd.Next(111111, 999999);
            ///return "" + randomNumber;

            // THOR: Disabled 2FA on mail. Just hardcode code for now
            return "1234";
        }

        private AccountData.ErrorCode VerifyNickname( string nickname )
        {
            if ( string.IsNullOrEmpty( nickname ) )
            {
                return AccountData.ErrorCode.ErrorInData;
            }

            // Only A-Z and 0-9
            if ( !Regex.IsMatch(nickname, @"^[a-zA-Z0-9]+$") )
            {
                return AccountData.ErrorCode.NicknameInvalidCharacters;
            }

            // Nickname already exist ?
            InternalAccountData accountData = _repository.GetAccountWithNickname(nickname);
            if ( accountData != null )
            {
                return AccountData.ErrorCode.NicknameAlreadyExist;
            }

            return AccountData.ErrorCode.OK;
        }

        private AccountData.ErrorCode VerifyUsername( string username )
        {
            if ( string.IsNullOrEmpty( username ) )
            {
                return AccountData.ErrorCode.ErrorInData;
            }

            // Only A-Z and 0-9
            if ( !Regex.IsMatch(username, @"^[a-zA-Z0-9]") )
            {
                return AccountData.ErrorCode.UsernameInvalidCharacters;
            }

            // Username already exist ?
            InternalAccountData accountData = _repository.GetAccountWithUsername(username);
            if ( accountData != null )
            {
                return AccountData.ErrorCode.UserAlreadyExist;
            }

            return AccountData.ErrorCode.OK;
        }

        private AccountData.ErrorCode VerifyPassword( string password )
        {
            if ( string.IsNullOrEmpty( password ) )
            {
                return AccountData.ErrorCode.ErrorInData;
            }

            if ( password.Length < 8 )
            {
                return AccountData.ErrorCode.PasswordInvalidLength;
            }

            if ( password.Length > 20 )
            {
                return AccountData.ErrorCode.PasswordInvalidLength;
            }

            // Only A-Z, 0-9, and %*()
            if ( !Regex.IsMatch(password, @"^[a-zA-Z0-9%*()]+$") )
            {
                return AccountData.ErrorCode.PasswordInvalidCharacters;
            }

            return AccountData.ErrorCode.OK;
        }

        private string VerifyEmail(string email)
        {
            if ( email == null )
            {
                return "";
            }

            // TODO : Verify email string

            return email;
        }

        private string generateHash(string password, byte[] salt) 
        {
            // derive a 256-bit subkey (use HMACSHA1 with 10,000 iterations)
            string hashed = Convert.ToBase64String(KeyDerivation.Pbkdf2(
                password: password,
                salt: salt,
                prf: KeyDerivationPrf.HMACSHA1,
                iterationCount: 10000,
                numBytesRequested: 256 / 8));
            return hashed;
        }

        private byte[] generateSalt() 
        {
            // generate a 128-bit (16*8) salt using a secure PRNG
            byte[] salt = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) 
            {
                rng.GetBytes(salt);
            }
            return salt; 
        }

        private string GenerateToken()
        {
            return Guid.NewGuid().ToString();
        }

        private string CreateToken(uint userId)
        {
            _repository.PurgeOldTokens(userId, _accountConfig.LoginTokenHistoryExpirationDays);
            var token = GenerateToken();
            return _repository.SaveToken( userId, token );
        }
    }
}