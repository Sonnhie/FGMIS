using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FGScanner.Util
{
    public static class PasswordHasher
    {
        public const int WorkFactor = 12;
        public const int MaximumPasswordBytes = 72;

        // Limit the cost before invoking bcrypt so a corrupt hash cannot request billions of rounds.
        private static readonly Regex SupportedHash = new(
            @"\A\$2[aby]\$(0[4-9]|1[0-6])\$[./A-Za-z0-9]{53}\z",
            RegexOptions.CultureInvariant);

        public static string HashPassword(string password)
        {
            if (!IsSupportedPassword(password))
            {
                throw new ArgumentException(
                    "Passwords must contain 1 to 72 UTF-8 bytes and cannot contain a null character.",
                    nameof(password));
            }

            // Standard bcrypt (without pre-hashing) remains compatible with PHP password_verify.
            return BCrypt.Net.BCrypt.HashPassword(password, BCrypt.Net.BCrypt.GenerateSalt(WorkFactor, 'b'));
        }

        public static PasswordVerificationResult VerifyPassword(
            string password, string storedPassword, bool allowLegacyPlaintext = false)
        {
            if (!IsSupportedPassword(password) || string.IsNullOrEmpty(storedPassword))
            {
                return PasswordVerificationResult.Failed;
            }

            if (storedPassword.StartsWith("$", StringComparison.Ordinal))
            {
                // Malformed or unsupported hashes must never fall back to plaintext comparison.
                if (storedPassword.Length != 60 || !SupportedHash.IsMatch(storedPassword))
                {
                    return PasswordVerificationResult.Failed;
                }

                try
                {
                    if (!BCrypt.Net.BCrypt.Verify(password, storedPassword))
                    {
                        return PasswordVerificationResult.Failed;
                    }

                    return BCrypt.Net.BCrypt.PasswordNeedsRehash(storedPassword, WorkFactor)
                        ? PasswordVerificationResult.SuccessRehashNeeded
                        : PasswordVerificationResult.Success;
                }
                catch (BCrypt.Net.SaltParseException)
                {
                    return PasswordVerificationResult.Failed;
                }
                catch (ArgumentException)
                {
                    return PasswordVerificationResult.Failed;
                }
            }

            if (!allowLegacyPlaintext)
            {
                return PasswordVerificationResult.Failed;
            }

            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes(storedPassword))
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Failed;
        }

        private static bool IsSupportedPassword(string password) =>
            !string.IsNullOrEmpty(password) && password.IndexOf('\0') < 0 &&
            Encoding.UTF8.GetByteCount(password) <= MaximumPasswordBytes;
    }

    public enum PasswordVerificationResult
    {
        Failed,
        Success,
        SuccessRehashNeeded
    }
}
