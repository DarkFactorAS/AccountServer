using System;
using System.Collections.Generic;

namespace AccountCommon.SharedModel
{
    public class AccountData
    {
        public enum ErrorCode
        {
            OK,
            UserDoesNotExist,
            UserAlreadyExist,
            ErrorInData,
            TokenLoginError,
            WrongPassword,
            InvalidUsername,
            UsernameInvalidCharacters,
            NicknameInvalidCharacters,
            PasswordInvalidLength,
            PasswordInvalidCharacters,
            NicknameAlreadyExist,
            NotValidEmail,
            NicknameAndUsernameEqual,
            // The calling OAuth2 client is not allowed to use admin functions (AccountServer AdminClients).
            NotAuthorized,
            // The account has the Blocked flag and cannot log in.
            UserBlocked,
            // LoginAdmin: the account does not have the Admin flag.
            NotAdmin,
            // The account has the MustChangePassword flag and must reset its password before logging in.
            MustChangePassword
        }

        public uint id { get; set; }
        public string? nickname { get; set; }
        public string? token { get; set; }
        public uint? flags { get; set; }

        public ErrorCode errorCode { get; set; }
        public string? errorMessage { get; set; }

        public AccountData()
        {
        }

        public AccountData(uint id, string nickname, string token, uint flags)
        {
            this.id = id;
            this.nickname = nickname;
            this.token = token;
            this.flags = flags;
        }

        public static AccountData Error(ErrorCode errorCode)
        {
            var data = new AccountData();
            data.errorCode = errorCode;
            data.errorMessage = GetErrorMessage(errorCode);
            return data;
        }

        private static string GetErrorMessage(ErrorCode errorCode)
        {
            switch (errorCode)
            {
                case ErrorCode.UserDoesNotExist:
                    return "User does not exist";
                case ErrorCode.UserAlreadyExist:
                    return "User already exist";
                case ErrorCode.ErrorInData:
                    return "Error in data";
                case ErrorCode.TokenLoginError:
                    return "Token Loginerror";
                case ErrorCode.WrongPassword:
                    return "Wrong username/password";
                case ErrorCode.InvalidUsername:
                    return "Invalid Username";
                case ErrorCode.UsernameInvalidCharacters:
                    return "Username has invalid characters";
                case ErrorCode.NicknameInvalidCharacters:
                    return "Nickname has invalid characters";
                case ErrorCode.PasswordInvalidCharacters:
                    return "Password contains invalid characters. Valid characters are A-Z, 0-9, and special characters +$%*()";
                case ErrorCode.NicknameAlreadyExist:
                    return "Nickname already exist";
                case ErrorCode.NotValidEmail:
                    return "Not valid email";
                case ErrorCode.NicknameAndUsernameEqual:
                    return "Nickname and username cannot be equal";
                case ErrorCode.PasswordInvalidLength:
                    return "Password length is invalid. Password must be between 8 and 20 characters long";
                case ErrorCode.NotAuthorized:
                    return "This client is not allowed to manage accounts";
                case ErrorCode.UserBlocked:
                    return "This account is blocked";
                case ErrorCode.NotAdmin:
                    return "This account is not an admin";
                case ErrorCode.MustChangePassword:
                    return "You must change your password before you can log in";
            }

            return "Unknown error";
        }
    }
}
