using FGScanner.Model;
using Microsoft.Data.SqlClient;
using System;
using System.Data;
using System.Threading.Tasks;

namespace FGScanner.Util
{
    public class UserService
    {
        private readonly db_connection _connection;

        public UserService()
        {
            _connection = new db_connection();
        }

        public async Task<AuthenticationResult> AuthenticateAsync(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || username.Length > 255 ||
                string.IsNullOrWhiteSpace(password))
            {
                return AuthenticationResult.Failed("The user ID or password is incorrect.");
            }

            using SqlConnection connection = _connection.Getconnection();
            await connection.OpenAsync();

            const string authenticationSql = @"
                SELECT TOP (1) id, password, name, role, group_id, status
                FROM users
                WHERE user_id COLLATE Latin1_General_CS_AS = @username;";

            UserModel user;
            string status;
            int userId;
            string storedPassword;

            using (SqlCommand command = new(authenticationSql, connection))
            {
                command.Parameters.Add("@username", SqlDbType.NVarChar, 255).Value = username;

                using SqlDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow);
                if (!await reader.ReadAsync())
                {
                    return AuthenticationResult.Failed("The user ID or password is incorrect.");
                }

                userId = Convert.ToInt32(reader["id"]);
                storedPassword = reader["password"] == DBNull.Value ? string.Empty : reader["password"].ToString();
                status = reader["status"] == DBNull.Value ? string.Empty : reader["status"].ToString();
                user = new UserModel
                {
                    Name = reader["name"] == DBNull.Value ? username : reader["name"].ToString(),
                    Role = reader["role"] == DBNull.Value ? string.Empty : reader["role"].ToString(),
                    UserGroup = reader["group_id"] == DBNull.Value ? 0 : Convert.ToInt32(reader["group_id"])
                };
            }

            PasswordVerificationResult verification = await Task.Run(() =>
                PasswordHasher.VerifyPassword(password, storedPassword, allowLegacyPlaintext: true));
            if (verification == PasswordVerificationResult.Failed)
            {
                return AuthenticationResult.Failed("The user ID or password is incorrect.");
            }

            if (status.Equals("Inactive", StringComparison.OrdinalIgnoreCase) ||
                status.Equals("Disabled", StringComparison.OrdinalIgnoreCase) ||
                status.Equals("Locked", StringComparison.OrdinalIgnoreCase))
            {
                return AuthenticationResult.Failed("This account is disabled. Contact an administrator.");
            }

            if (string.IsNullOrWhiteSpace(user.Role) || user.UserGroup <= 0)
            {
                return AuthenticationResult.Failed("This account does not have a valid role or user group.");
            }

            string passwordHash = verification == PasswordVerificationResult.SuccessRehashNeeded
                ? await Task.Run(() => PasswordHasher.HashPassword(password))
                : storedPassword;

            // Save any upgrade and login activity together. Do not overwrite a concurrent password reset
            // or establish a session if the account was disabled or its permissions changed while hashing.
            const string activitySql = @"
                UPDATE users
                SET password = @passwordHash, last_login_date = GETDATE(), last_active = GETDATE()
                WHERE id = @id
                  AND CONVERT(varbinary(max), CONVERT(nvarchar(max), password))
                      = CONVERT(varbinary(max), @originalPassword)
                  AND (status IS NULL OR status COLLATE Latin1_General_CI_AS NOT IN ('Inactive', 'Disabled', 'Locked'))
                  AND role COLLATE Latin1_General_BIN2 = @role
                  AND group_id = @groupId;";

            using (SqlCommand command = new(activitySql, connection))
            {
                command.Parameters.Add("@id", SqlDbType.Int).Value = userId;
                command.Parameters.Add("@passwordHash", SqlDbType.NVarChar, 255).Value = passwordHash;
                command.Parameters.Add("@originalPassword", SqlDbType.NVarChar, 255).Value = storedPassword;
                command.Parameters.Add("@role", SqlDbType.NVarChar, 50).Value = user.Role;
                command.Parameters.Add("@groupId", SqlDbType.Int).Value = user.UserGroup;
                if (await command.ExecuteNonQueryAsync() != 1)
                {
                    return AuthenticationResult.Failed("The account changed during sign-in. Please try again.");
                }
            }

            return AuthenticationResult.Succeeded(user);
        }
    }

    public sealed class AuthenticationResult
    {
        private AuthenticationResult(bool isSuccess, UserModel user, string errorMessage)
        {
            IsSuccess = isSuccess;
            User = user;
            ErrorMessage = errorMessage;
        }

        public bool IsSuccess { get; }
        public UserModel User { get; }
        public string ErrorMessage { get; }

        public static AuthenticationResult Succeeded(UserModel user) => new(true, user, string.Empty);
        public static AuthenticationResult Failed(string message) => new(false, null, message);
    }
}
