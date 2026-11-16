# Password authentication

FGScanner verifies standard bcrypt hashes using BCrypt.Net-Next. Existing
`$2a$`, `$2b$`, and PHP `$2y$` hashes work without a database conversion. The
existing `users.password` column (255 characters in the EF mapping) has room for
the 60-character bcrypt hash, so no schema change is required.

New hashes use a random salt and cost 12. Successful sign-ins upgrade hashes with
a lower cost and any remaining plaintext passwords to bcrypt. Incorrect passwords,
disabled/locked accounts, and accounts without a valid role/group are never
upgraded. The update checks that the original credential and permissions still
match, avoiding overwriting a concurrent password reset. Two simultaneous first
sign-ins may require one user to retry after the other upgrades the credential.

Deploy the updated login to all clients before users sign in: older clients that
compare plaintext passwords cannot authenticate accounts once upgraded. Any other
application using this table must verify standard bcrypt hashes as well.

For future account creation or password resets, store the result of
`FGScanner.Util.PasswordHasher.HashPassword(password)` in `users.password` using
a parameterized query. These flows are not present in this project. Do not use
enhanced/pre-hashed bcrypt if the same table is shared with PHP `password_verify`.

Passwords are case-sensitive and are not trimmed. To prevent bcrypt silently
ignoring part of a password, inputs must contain 1–72 UTF-8 bytes and no null
characters. Accounts exceeding that limit need a password reset. Stored values
beginning with `$` are reserved for hashes; malformed/unsupported hashes never
fall back to plaintext matching, so legacy plaintext passwords starting with `$`
also need a reset. Supported bcrypt costs are 4–16; higher costs are rejected to
bound verification time. Stronger supported hashes are preserved.

Plaintext compatibility is explicitly enabled in `UserService` for the transition;
after all accounts are migrated, change `allowLegacyPlaintext` to `false`. Users
who have not signed in still have their old plaintext credential until migrated
or reset. No database was accessed or migrated when implementing this feature.

References: [BCrypt.Net-Next](https://www.nuget.org/packages/BCrypt.Net-Next/4.2.0)
and [OWASP password storage guidance](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html).
