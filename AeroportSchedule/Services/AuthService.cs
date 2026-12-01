using System;
using System.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;

namespace AeroportSchedule.Services
{
    public class AuthResult
    {
        public bool Success { get; set; }
        public string Error { get; set; }
    }

    public class AuthService
    {
        /// <summary>
        /// SHA-256 в виде 64 hex-символов — в таком виде пароль хранится
        /// в dbo.AppUser.PasswordHash.
        /// </summary>
        public static string Sha256(string text)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes)
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public AuthResult Login(string login, string password)
        {
            login = (login ?? "").Trim();
            if (login.Length == 0)
                return new AuthResult { Error = "Введите логин." };
            if ((password ?? "").Length == 0)
                return new AuthResult { Error = "Введите пароль." };

            var hash = Sha256(password);

            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "SELECT u.UserID, u.FullName, r.Code, r.Name " +
                "FROM dbo.AppUser u " +
                "JOIN dbo.AppRole r ON r.RoleID = u.RoleID " +
                "WHERE u.Login = @login AND u.PasswordHash = @hash AND u.IsActive = 1", conn))
            {
                cmd.Parameters.AddWithValue("@login", login);
                cmd.Parameters.AddWithValue("@hash", hash);

                using (var reader = cmd.ExecuteReader())
                {
                    if (!reader.Read())
                        return new AuthResult
                        {
                            Error = "Неверный логин или пароль (либо учётная запись отключена)."
                        };

                    Session.Start(
                        reader.GetInt32(0),
                        login,
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.GetString(3));

                    return new AuthResult { Success = true };
                }
            }
        }
    }
}
