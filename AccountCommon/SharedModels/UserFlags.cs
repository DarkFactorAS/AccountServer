using System;

namespace AccountCommon.SharedModel
{
    /// <summary>
    /// Bits stored in users.flags. Mirrors the user_flags table (AccountDatabasePatcher patch 10).
    /// A user can have several at once, e.g. Admin | Blocked.
    /// </summary>
    [Flags]
    public enum UserFlags : uint
    {
        None = 0,
        Admin = 1,
        Editor = 2,
        Blocked = 4,
        // The account must set a new password (reset password flow) before it can log in again.
        MustChangePassword = 8,

        All = Admin | Editor | Blocked | MustChangePassword
    }
}
