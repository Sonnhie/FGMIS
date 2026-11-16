using FGScanner.Util;
using Xunit;

namespace FGScanner.Tests;

public class PasswordHasherTests
{
    // Independent fixture from PHP's password_verify documentation:
    // https://www.php.net/manual/en/function.password-verify.php
    private const string PhpHash = "$2y$12$4Umg0rCJwMswRw/l.SwHvuQV01coP0eWmGzd61QH2RvAOMANUBGC.";

    [Theory]
    [InlineData("2a")]
    [InlineData("2b")]
    [InlineData("2y")]
    public void VerifyPassword_ExistingBcryptRevisions_AcceptCorrectPassword(string revision)
    {
        string hash = PhpHash.Replace("2y", revision);

        Assert.Equal(PasswordVerificationResult.Success,
            PasswordHasher.VerifyPassword("rasmuslerdorf", hash));
    }

    [Fact]
    public void VerifyPassword_PhpHashAtCurrentCost_DoesNotNeedRehash()
    {
        const string hash = "$2y$12$Y7LETq.zS/D1DqYlh4I6beRvX8nF/VEJKnjOLGz6d9.jJKleH.d0a";

        Assert.Equal(PasswordVerificationResult.Success,
            PasswordHasher.VerifyPassword(@"WjswE$v?(n2/", hash));
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("Rasmuslerdorf")]
    [InlineData("rasmuslerdorf ")]
    public void VerifyPassword_WrongPassword_Fails(string password)
    {
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword(password, PhpHash, allowLegacyPlaintext: true));
    }

    [Fact]
    public void VerifyPassword_StoredHashCannotBeUsedAsPassword()
    {
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword(PhpHash, PhpHash, allowLegacyPlaintext: true));
    }

    [Fact]
    public void HashPassword_UsesUniqueSaltsAndCurrentCost()
    {
        const string password = " S\u00ebcret\u5bc6\u7801! ";
        string first = PasswordHasher.HashPassword(password);
        string second = PasswordHasher.HashPassword(password);

        Assert.NotEqual(first, second);
        Assert.StartsWith("$2b$12$", first);
        Assert.Equal(60, first.Length);
        Assert.Equal(PasswordVerificationResult.Success, PasswordHasher.VerifyPassword(password, first));
        Assert.Equal(PasswordVerificationResult.Failed, PasswordHasher.VerifyPassword(password.Trim(), first));
    }

    [Fact]
    public void VerifyPassword_StrongerHash_IsNotDowngraded()
    {
        string hash = BCrypt.Net.BCrypt.HashPassword("test", workFactor: 13);

        Assert.Equal(PasswordVerificationResult.Success, PasswordHasher.VerifyPassword("test", hash));
    }

    [Fact]
    public void VerifyPassword_PlaintextRequiresExplicitMigrationAndRehash()
    {
        Assert.Equal(PasswordVerificationResult.Failed, PasswordHasher.VerifyPassword("legacy", "legacy"));
        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded,
            PasswordHasher.VerifyPassword("legacy", "legacy", allowLegacyPlaintext: true));
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword("Legacy", "legacy", allowLegacyPlaintext: true));
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword("legacy", "legacy ", allowLegacyPlaintext: true));
    }

    [Theory]
    [InlineData("$2y$10$broken")]
    [InlineData("$2x$10$u3XfEiRife.cNffWS0aD9OUPdFLVsiedZcGA/fXXeRyZBlvjGyS3e")]
    [InlineData("$2y$03$u3XfEiRife.cNffWS0aD9OUPdFLVsiedZcGA/fXXeRyZBlvjGyS3e")]
    [InlineData("$2y$31$u3XfEiRife.cNffWS0aD9OUPdFLVsiedZcGA/fXXeRyZBlvjGyS3e")]
    [InlineData("$2y$10$!3XfEiRife.cNffWS0aD9OUPdFLVsiedZcGA/fXXeRyZBlvjGyS3e")]
    [InlineData("$argon2id$unsupported")]
    public void VerifyPassword_MalformedOrUnsupportedHash_DoesNotFallBackToPlaintext(string hash)
    {
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword(hash, hash, allowLegacyPlaintext: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("password\0suffix")]
    public void VerifyPassword_InvalidInput_Fails(string? password)
    {
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword(password!, PhpHash));
        Assert.Throws<ArgumentException>(() => PasswordHasher.HashPassword(password!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void VerifyPassword_MissingStoredPassword_Fails(string? storedPassword)
    {
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword("test", storedPassword!, allowLegacyPlaintext: true));
    }

    [Fact]
    public void VerifyPassword_RejectsBcryptTruncationIncludingMultibytePasswords()
    {
        string maximum = new('a', 72);
        string hash = BCrypt.Net.BCrypt.HashPassword(maximum, workFactor: 4);

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded,
            PasswordHasher.VerifyPassword(maximum, hash));
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword(maximum + "b", hash));
        Assert.Equal(PasswordVerificationResult.Failed,
            PasswordHasher.VerifyPassword(new string('\u00e9', 37), hash));
        Assert.Throws<ArgumentException>(() => PasswordHasher.HashPassword(maximum + "b"));
        Assert.Throws<ArgumentException>(() => PasswordHasher.HashPassword(new string('\u00e9', 37)));
    }
}
