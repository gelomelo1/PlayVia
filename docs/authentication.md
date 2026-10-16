# Authentication and registration

PlayVia uses ASP.NET Core Identity, email/password credentials, and HTTP-only
cookie sessions. Registration is email-first: no Identity user or password is
created until the email link has been verified and the user completes the
registration form. Existing confirmed accounts keep their email/password login.

## API

Every state-changing request, including read-only token verification (which is
implemented as POST to keep the bearer token out of URLs), requires the existing
antiforgery cookie and `X-CSRF-TOKEN` request header. Obtain the request token
from `GET /api/auth/csrf`; browser requests must include cookies.

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/api/auth/csrf` | Issue an antiforgery cookie and request token |
| POST | `/api/auth/registration/start` | Start or resume registration by email |
| POST | `/api/auth/registration/verify` | Read-only validation of registration ID and token |
| POST | `/api/auth/registration/complete` | Create the Identity account after verification |
| POST | `/api/auth/registration/resend` | Replace the current link and send another message |
| GET | `/api/auth/display-name/availability?displayName=...` | Public display-name feedback |
| POST | `/api/auth/login` | Start a cookie session after email confirmation |
| POST | `/api/auth/password/forgot` | Request a password reset email |
| POST | `/api/auth/password/reset` | Set a new password using a reset token |
| GET | `/api/auth/me` | Return the signed-in user's profile |
| POST | `/api/auth/logout` | End the current session |

Start and resend always return the same accepted message and status regardless
of whether an email is new, pending, or belongs to a completed account. Identity
accounts are not created at start. Usernames (display names) are case-insensitive
unique public identifiers; availability feedback is advisory and is checked
again while creating the account. Password requirements match Identity:
12–128 characters with lowercase, uppercase, numeric, and non-alphanumeric
characters.

## Pending registration lifecycle

Pending registrations are stored separately from `AspNetUsers`, keyed by the
Identity-normalized email. Verification tokens contain 256 bits of cryptographic
randomness. The database stores a SHA-256 token hash for validation and a
Data-Protection-encrypted copy used by the retryable mail worker. Raw tokens are
not stored in Hangfire arguments or logged. Replacing a token increments a
version; old jobs are discarded, and the email job holds a row lock while
delivery is in progress so a replacement cannot race with an outdated send.

Verification links are placed in the URL fragment, which browsers do not send
to the API or as a referrer. The frontend copies the values to tab-scoped
session storage for refresh recovery, removes the fragment immediately, and
submits tokens in request bodies. The frontend page sets a `no-referrer` policy.
Verification is non-consuming; only successful account creation consumes the
token and deletes the pending record.

Tokens expire 24 hours after issuance. Pending records expire seven days after
their original creation; resending never extends that lifetime. Resends are
limited to five messages per email address in a rolling 24-hour window, with
additional per-IP API limits. Existing pending records reuse a still-valid
token unless the user explicitly requests a resend. Expired records may be
restarted. The daily cleanup job removes records older than seven days, while
all verification and completion requests independently reject expired records.

## Password reset

`POST /api/auth/password/forgot` returns the same accepted response whether or
not the address belongs to a confirmed account. Eligible accounts receive a
single-use ASP.NET Core Identity password-reset token by email. The reset email
is queued on the `emails` Hangfire queue; its job argument contains only the
user ID and a Data-Protection-protected token. Reset links place the token in
the URL fragment, which the frontend removes immediately and submits only in
the request body. The Identity token expires after 24 hours. Successful reset
invalidates existing Identity security-stamp-based tokens and the user must
sign in again with the new password. Reset requests and completions also have
per-IP rate limits.

## Hangfire maintenance and email

Transactional email jobs remain immediate asynchronous Hangfire jobs on the
`emails` queue. The registration job stores only a pending-record ID and token
version in Hangfire; the protected token is read from the database at execution.
The existing SMTP configuration and retry behavior are used.

All recurring maintenance registration is centralized in `HangfireRecurringJobs`.
The pending-registration cleanup job runs once per day at 03:00 UTC by default.
Change `BackgroundJobs__DailyMaintenanceCron` and `BackgroundJobs__TimeZone` to
configure the shared daily maintenance schedule. Recurring jobs are registered
during normal API startup, not the `--migrate` execution path.

Configure email delivery using:

| Variable | Purpose |
| --- | --- |
| `Email__Smtp__Host` | SMTP hostname |
| `Email__Smtp__Port` | SMTP port (default `587`) |
| `Email__Smtp__Username` | Optional SMTP username |
| `Email__Smtp__Password` | SMTP password; required when username is set |
| `Email__Smtp__FromAddress` | Sender email address |
| `Email__Smtp__FromName` | Sender display name (default `PlayVia`) |
| `Email__Smtp__UseSsl` | Set `true` for implicit TLS; otherwise STARTTLS is required |
| `Email__Smtp__CheckCertificateRevocation` | Check SMTP certificate revocation (default `true`) |
| `Authentication__EmailConfirmation__FrontendBaseUrl` | Frontend origin, e.g. `https://playvia.example` |

SMTP secrets belong in the deployment secret store, not committed config.
Production Compose maps the existing SMTP and frontend URL variables. The
database migration command also provisions the confirmed `PlayVia` platform
owner account using this configured sender address. The account has no password
by default and cannot use the password-reset flow; use its database ID as the
owner for official server definitions.
Production defaults to `noreply@playvia.com`, and a configured sender-address
change is synchronized when the migration command runs.

## Migration and legacy accounts

Back up the database before applying the new migration using the normal
deployment migration step (`--migrate`). It adds `PendingRegistrations`,
backfills normalized display names, and enforces unique indexes. Existing
duplicate display names are disambiguated by appending a stable user-ID suffix;
blank legacy names are assigned a stable `User-<ID>` name.

Already-confirmed Identity accounts are unchanged. Legacy unconfirmed Identity
rows are **not deleted, confirmed, or allowed to authenticate**. Their email
and username are moved to a reserved `legacy-<ID>@invalid.playvia` address so
that the actual email can begin the new verified flow. Their old password hash
remains quarantined in the existing row and is never used to create the new
account. This migration intentionally does not transfer legacy passwords.

## Browser security and limits

The existing MVC global antiforgery filter remains enabled. The Axios client
centralizes and caches CSRF request tokens and clears the cache after successful
login/logout. Session cookies remain HTTP-only, `SameSite=Lax`, and Secure
outside Development. Login preserves Identity lockout behavior and requires
confirmed email. API rate limits are applied per remote IP, while email-send
limits are persisted with the pending registration. Deploy behind HTTPS and
configure the reverse proxy so the API receives a trustworthy client IP for
per-IP rate limits. In Compose, set `PLAYVIA_TRUSTED_PROXY_IP` to the stable
internal IP address assigned to the Nginx container; the API trusts forwarded
headers only from explicitly configured proxy addresses.

Production Compose persists Data Protection keys in the existing
`data-protection-keys` volume. This key ring is required to decrypt pending
registration email payloads after restarts; protect it in backups and share it
across API replicas.
