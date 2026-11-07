// GENERATED FILE: do not edit by hand. Regenerate with `npm run api:types` (frontend/).
// Source: the API's OpenAPI document (/swagger/v1/swagger.json).

export interface paths {
    "/api/v1/auth/csrf": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Issues an anti-forgery token for the `X-CSRF-TOKEN` header and sets the antiforgery cookie.
         *     The token is bound to the caller (anonymous or signed in); fetch a new one after signing in or
         *     out. Anonymous (security-zone §7). 60 requests per IP per minute.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.CsrfTokenResponse"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/login": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Signs in with email and password and sets the `lp_at` and `lp_rt` cookies. Every
         *     failure is the same `401 auth.invalid_credentials`. Requires a frontend Origin and a CSRF
         *     token; fetch a new CSRF token afterwards (it is bound to the signed-in user). Rate limited per
         *     IP (10/minute) and per email (5/5 minutes). Tokens are never in the response body.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.LoginRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.LoginRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.LoginRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.MeResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/refresh": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Rotates the refresh token from the `lp_rt` cookie (the only accepted source) and sets new
         *     `lp_at` and `lp_rt` cookies; `204`, no body. Requires a frontend Origin and a CSRF
         *     token. `401 auth.session_invalid` clears both cookies; `409 auth.refresh_in_progress`
         *     (another tab just refreshed) changes nothing. 30 requests per IP per minute. Anonymous: the
         *     access token may already have expired.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/logout": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Signs out: revokes the caller's own session (from a valid access token and/or the `lp_rt`
         *     cookie, so it works after the access token expired) and clears both cookies. Always `204`,
         *     also when there was nothing to revoke. Requires a frontend Origin and a CSRF token; fetch a new
         *     CSRF token afterwards. 20 requests per IP per minute.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/forgot-password": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Requests a password-reset email. Always `202 Accepted` with no body, whether or not the address
         *     belongs to an account that may reset its password; only an eligible account gets an email (with a
         *     one-time link, valid 60 minutes, that supersedes earlier ones). Requires a frontend Origin and a CSRF
         *     token. Rate limited per IP (5 per 15 minutes) and per normalized address (3 per hour).
         *     `503 auth.email_unavailable` for every request while email delivery is not configured.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.ForgotPasswordRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.ForgotPasswordRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.ForgotPasswordRequest"];
                };
            };
            responses: {
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Service Unavailable */
                503: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/reset-password": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sets a new password with the token from a reset link. `204`: the password is replaced, every
         *     session of the account is revoked, and the caller's authentication cookies are cleared (sign in again).
         *     `400 auth.token_invalid` for every unusable token (unknown, expired, used, superseded) or account;
         *     `400 validation.failed` on `newPassword` when the password policy rejects it, in which case
         *     the token stays usable. Requires a frontend Origin and a CSRF token. 5 requests per IP per 15 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.ResetPasswordRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.ResetPasswordRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.ResetPasswordRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/accept-invitation": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Accepts an invitation with the token from its link and sets the account's password; the email address is
         *     confirmed and the role fixed at invitation time is kept. `204`; the user then signs in (no session is
         *     created). `400 auth.token_invalid` for every unusable token or account that cannot accept;
         *     `400 validation.failed` on `password` when the policy rejects it, in which case the link stays
         *     usable. Requires a frontend Origin and a CSRF token. 10 requests per IP per 15 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.AcceptInvitationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.AcceptInvitationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.AcceptInvitationRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/localization": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Returns the platform default language and the enabled languages. Public: the frontend uses it to
         *     choose a language when the visitor has no preference. Contains no user or sensitive data.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Platform.LocalizationSettingsResponse"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The signed-in user: id, email, name, role, effective permissions, preferred and effective language,
         *     and the current session with its access-token expiry. Only safe values; never tokens, hashes,
         *     stamps or lockout data.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.MeResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/language": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Sets the signed-in user's interface language: `bn`, `en` (enabled languages only) or
         *     `null` to follow the platform default. Requires a frontend Origin and a CSRF token. 20 requests
         *     per IP per minute. The language never affects authorization.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.UpdateLanguageRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.UpdateLanguageRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.UpdateLanguageRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.LanguagePreferenceResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/sessions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The signed-in user's active sessions (S1.6a), most recently seen first; `isCurrent` marks this
         *     request's session. A plain array (bounded: only active sessions). Fields: `id`, `createdAt`,
         *     `lastSeenAt` (last sign-in or refresh), `expiresAt`, `ipAddress`, `userAgent`,
         *     `isCurrent`; never stamps, tokens or their hashes.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.SessionResponse"][];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/sessions/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        post?: never;
        /**
         * Ends one of the signed-in user's own active sessions and its refresh tokens (S1.6a); it stops working on
         *     its next request. Ending the current session signs out: the authentication cookies are cleared. `204`.
         *     `404 auth.session_not_found` for an unknown, inactive or another user's session. Requires a frontend
         *     Origin and a CSRF token.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/sessions/revoke-others": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Ends every other active session of the signed-in user and their refresh tokens (S1.6a); this session stays.
         *     `200 {revokedSessions}`. Requires a frontend Origin and a CSRF token.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RevokedSessionsResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/password": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Changes the signed-in user's password (S1.6c). `204`: the password is replaced, every session of the
         *     account ends (this one included), and a new session is issued here with new `lp_at` and `lp_rt`
         *     cookies; fetch a new CSRF token afterwards. `400 auth.password_incorrect` for a current password that is not
         *     accepted (wrong, or the account is locked out; failures count toward the lockout); `400 validation.failed`
         *     on `newPassword` when the policy rejects it; `401 auth.session_invalid` (cookies cleared) when the
         *     session ended meanwhile; `429` after 5 attempts per user in 15 minutes. Requires a frontend Origin and a
         *     CSRF token.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.ChangePasswordRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.ChangePasswordRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.ChangePasswordRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/system/info": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Returns the service name, build version and server time. Used to verify the versioned API is reachable. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.System.SystemInfoResponse"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/system/health": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Runs the dependency checks (the same ones as `/health/ready`) and returns a sanitized report:
         *     names, states and durations only. Always 200 when the API itself answers; read `status` for
         *     the result. Infrastructure probes use `/health/ready`, which returns 503 when unhealthy.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.System.HealthReportResponse"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/users": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The paged user list (deleted accounts excluded): filter by `role`, `status` and
         *     `invitationPending`, search the email and name (`search`, at most 100 characters), sort by
         *     `createdAt`, `fullName`, `email` or `lastLoginAt` (default `-createdAt`). `page`
         *     from 1, `pageSize` 1–100 (default 20). Requires `users.read`; `400 validation.failed` for an
         *     invalid query. Never contains passwords, tokens, hashes, security stamps or lockout counters.
         */
        get: {
            parameters: {
                query?: {
                    /** @description 1-based page number (default 1). */
                    Page?: number;
                    /** @description Items per page: 1–100 (default 20). */
                    PageSize?: number;
                    /** @description Comma-separated fields from LearningPlatform.Contracts.Identity.UserSortFields; prefix `-` for descending. Default `-createdAt`. */
                    Sort?: string;
                    /** @description Case-insensitive substring of the email address or the full name; at most 100 characters. */
                    Search?: string;
                    /** @description Role name: `SuperAdmin`, `AcademicAdmin`, `Marketing` or `Student`. */
                    Role?: string;
                    /** @description Account status: `Active`, `Suspended`, `Blocked` or `Disabled`. */
                    Status?: string;
                    /** @description `true`: only accounts whose invitation is not accepted yet; `false`: only the others. */
                    InvitationPending?: boolean;
                };
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Identity.UserSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/users/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * One account's details, including its status, the pending invitation's expiry and a read-only lockout end.
         *     Requires `users.read`. `404 identity.user.not_found` for an unknown or deleted account, or one the
         *     caller may not see.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.UserDetailResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/users/{id}/status": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Changes an account's status (S1.5b): `Active`, `Suspended` (optional future `suspendedUntil`),
         *     `Blocked` or `Disabled`, with a reason of 1–500 characters for every non-active status. A non-active
         *     status ends every session of the account and invalidates its outstanding reset and invitation links at once.
         *     `200` with the updated details. `400 validation.failed`; `403` without
         *     `users.manage-status`, or `identity.user.unblock_forbidden` when a non-SuperAdmin blocks or unblocks;
         *     `404 identity.user.not_found`; `422 identity.user.self_change_forbidden`,
         *     `identity.user.last_superadmin` or `identity.user.superadmin_protected`. Requires a frontend Origin
         *     and a CSRF token.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.ChangeUserStatusRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.ChangeUserStatusRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.ChangeUserStatusRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.UserDetailResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unprocessable Content */
                422: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/users/{id}/sessions/revoke": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Ends every active session of an account and its refresh tokens (S1.6b): they stop working on their next
         *     request. The account's status, security stamp and reset/invitation links are not touched. `200` with
         *     `{revokedSessions}` (possibly 0). `403` without `sessions.manage`; <c>404
         *     identity.user.not_found</c>; `422 identity.user.self_change_forbidden` (use `/me/sessions`),
         *     `identity.user.last_superadmin` or `identity.user.superadmin_protected`. Requires a frontend Origin
         *     and a CSRF token.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RevokedSessionsResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unprocessable Content */
                422: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/users/invitations": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Invites a new account: `201` with the account (role fixed now), the link's expiry and whether the
         *     email was sent. The token is never returned. `400 validation.failed`; `403` without
         *     `users.invite` or for a type the caller may not create; `409 identity.account.email_taken`;
         *     `503 auth.email_unavailable` while email delivery is disabled. 10 per IP per hour.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.CreateInvitationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.CreateInvitationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.CreateInvitationRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.InvitationResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Service Unavailable */
                503: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/users/{id}/invitations/resend": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sends a pending invitation again with a new link (the previous links stop working). `202` with the
         *     new expiry and whether the email was sent; never the token. `404 identity.invitation.not_found` when
         *     the account does not exist, has accepted, is not active, or is not one the caller may manage.
         *     `503 auth.email_unavailable` while email delivery is disabled. 3 per invitation per hour.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.InvitationResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Service Unavailable */
                503: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
}
export type webhooks = Record<string, never>;
export interface components {
    schemas: {
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Identity.UserSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Identity.UserSummaryResponse"][];
            /**
             * Format: int32
             * @description 1-based page number.
             */
            page: number;
            /**
             * Format: int32
             * @description Requested page size.
             */
            pageSize: number;
            /**
             * Format: int32
             * @description Total number of items across all pages.
             */
            totalCount: number;
            /**
             * Format: int32
             * @description Total number of pages.
             */
            readonly totalPages: number;
        };
        /** @description Body of `POST /api/v1/auth/accept-invitation`. */
        "LearningPlatform.Contracts.Identity.AcceptInvitationRequest": {
            /** @description The token from the invitation link (the URL fragment `#token=…`). */
            token: string;
            /** @description The account's password; checked against the password policy. */
            password: string;
        };
        /** @description Body of `PUT /api/v1/me/password` (S1.6c). */
        "LearningPlatform.Contracts.Identity.ChangePasswordRequest": {
            /** @description The account's current password. */
            currentPassword: string;
            /** @description The new password; checked against the password policy. */
            newPassword: string;
        };
        /** @description Body of `POST /api/v1/users/{id}/status`. */
        "LearningPlatform.Contracts.Identity.ChangeUserStatusRequest": {
            /** @description `Active`, `Suspended`, `Blocked` or `Disabled`. */
            status: string;
            /** @description Required (1–500 characters) for `Suspended`, `Blocked` and `Disabled`; ignored and cleared for `Active`. */
            reason?: string | null;
            /**
             * Format: date-time
             * @description Optional end of a suspension (UTC, in the future); only with `Suspended`.
             */
            suspendedUntil?: string | null;
        };
        /** @description Body of `POST /api/v1/users/invitations`. */
        "LearningPlatform.Contracts.Identity.CreateInvitationRequest": {
            /** @description The invitee's email address (their sign-in identifier). */
            email: string;
            /** @description The invitee's name, as shown in the invitation email. */
            fullName: string;
            /** @description `bn`, `en` or `null` (the platform default); also the email's language. */
            preferredLanguage?: string | null;
            /** @description The account type (LearningPlatform.Contracts.Identity.InvitationTypes). The server derives the role from it; a role is never accepted. */
            type: string;
        };
        /**
         * @description Anti-forgery request token for the `X-CSRF-TOKEN` header. It is bound to the antiforgery
         *     cookie and to the caller (anonymous or signed in), so fetch a new one after signing in or out, and
         *     once more when a request fails with `auth.csrf_invalid`.
         */
        "LearningPlatform.Contracts.Identity.CsrfTokenResponse": {
            token: string;
        };
        /** @description Body of `POST /api/v1/auth/forgot-password`. */
        "LearningPlatform.Contracts.Identity.ForgotPasswordRequest": {
            /** @description The account's email address. The answer is the same whether or not an account exists. */
            email: string;
        };
        /** @description An invitation that was created or resent. Never contains the token or the link. */
        "LearningPlatform.Contracts.Identity.InvitationResponse": {
            /**
             * Format: uuid
             * @description The invited account.
             */
            userId: string;
            /** @description The invitee's email address. */
            email: string;
            /** @description The invitee's name. */
            fullName: string;
            /** @description The role fixed at invitation time. */
            role: string;
            /** @description The invitee's language (`null`: the platform default). */
            preferredLanguage?: string | null;
            /**
             * Format: date-time
             * @description When the current invitation link expires (UTC).
             */
            invitationExpiresAt: string;
            /** @description `false` when the account and invitation were saved but the email could not be delivered (resend later). */
            emailSent: boolean;
        };
        "LearningPlatform.Contracts.Identity.LanguagePreferenceResponse": {
            /** @description The stored preference, or `null` when it follows the platform default. */
            preferredLanguage?: string | null;
            /** @description The language the interface uses for this user now. */
            effectiveLanguage: string;
        };
        /** @description Sign-in with email and password (decision D5). M:LearningPlatform.Contracts.Identity.LoginRequest.ToString never shows the password. */
        "LearningPlatform.Contracts.Identity.LoginRequest": {
            email: string;
            password: string;
        };
        /**
         * @description The signed-in user, as returned by sign-in (and `GET /api/v1/me` from S1.3f). Only safe values:
         *     never tokens, password hashes, security stamps, lockout data or status internals.
         */
        "LearningPlatform.Contracts.Identity.MeResponse": {
            /**
             * Format: uuid
             * @description The user id.
             */
            id: string;
            /** @description The user's own email address. */
            email: string;
            /** @description Display name. */
            fullName: string;
            /** @description One of the four system roles. */
            role: string;
            /** @description Permission codes the user holds (SuperAdmin: all). Resolved on the server. */
            permissions: string[];
            /** @description `bn`, `en`, or `null` to follow the platform default. */
            preferredLanguage?: string | null;
            /** @description The language the interface uses for this user. */
            effectiveLanguage: string;
            session: components["schemas"]["LearningPlatform.Contracts.Identity.MeSessionResponse"];
        };
        "LearningPlatform.Contracts.Identity.MeSessionResponse": {
            /**
             * Format: uuid
             * @description The session id (the token's `sid`).
             */
            id: string;
            /**
             * Format: date-time
             * @description When the current access token expires (UTC); refresh before then.
             */
            accessTokenExpiresAt: string;
        };
        /** @description Body of `POST /api/v1/auth/reset-password`. */
        "LearningPlatform.Contracts.Identity.ResetPasswordRequest": {
            /** @description The token from the reset link (the URL fragment `#token=…`). */
            token: string;
            /** @description The new password; checked against the password policy. */
            newPassword: string;
        };
        /** @description How many sessions a bulk revocation ended. */
        "LearningPlatform.Contracts.Identity.RevokedSessionsResponse": {
            /**
             * Format: int32
             * @description The number of sessions revoked (0 when there was nothing to revoke).
             */
            revokedSessions: number;
        };
        /**
         * @description One of the signed-in user's active sessions (`GET /api/v1/me/sessions`, S1.6a). Only these fields:
         *     never a security stamp, token, token hash, refresh-token record or second-factor state.
         */
        "LearningPlatform.Contracts.Identity.SessionResponse": {
            /**
             * Format: uuid
             * @description The session id (the access token's `sid`).
             */
            id: string;
            /**
             * Format: date-time
             * @description When the session was signed in (UTC).
             */
            createdAt: string;
            /**
             * Format: date-time
             * @description The last sign-in or refresh of this session (UTC); not updated on every request.
             */
            lastSeenAt: string;
            /**
             * Format: date-time
             * @description When the session ends unless refreshed again (UTC, sliding 14 days).
             */
            expiresAt: string;
            /** @description The client address at sign-in, shown in full to its owner. */
            ipAddress?: string | null;
            /** @description The browser's user agent at sign-in (at most 512 characters, as received). */
            userAgent?: string | null;
            /** @description Whether this is the session of the request. */
            isCurrent: boolean;
        };
        "LearningPlatform.Contracts.Identity.UpdateLanguageRequest": {
            /** @description An enabled language code (`bn`, `en`), or `null` to follow the platform default. */
            language?: string | null;
        };
        /** @description One account's details. Never contains a password, token, hash, security stamp or lockout counter. */
        "LearningPlatform.Contracts.Identity.UserDetailResponse": {
            /**
             * Format: uuid
             * @description The account id.
             */
            id: string;
            /** @description The sign-in email address. */
            email: string;
            /** @description The account's name. */
            fullName: string;
            /** @description The role name. */
            role: string;
            /** @description The stored status. */
            status: string;
            /** @description The reason recorded with the current status, if any. */
            statusReason?: string | null;
            /**
             * Format: date-time
             * @description When the status last changed (UTC), if ever.
             */
            statusChangedAt?: string | null;
            /**
             * Format: date-time
             * @description When a suspension ends (UTC), if set.
             */
            suspendedUntil?: string | null;
            /** @description Whether the email address is confirmed. */
            emailConfirmed: boolean;
            /** @description The invitation has not been accepted yet. */
            invitationPending: boolean;
            /**
             * Format: date-time
             * @description When the current invitation link expires (UTC); `null` when there is no usable link.
             */
            invitationExpiresAt?: string | null;
            /** @description `bn`, `en` or `null` (the platform default). */
            preferredLanguage?: string | null;
            /**
             * Format: date-time
             * @description Until when sign-in is locked after failed attempts (UTC); `null` when not locked. Read-only.
             */
            lockedOutUntil?: string | null;
            /**
             * Format: date-time
             * @description The last successful sign-in (UTC), if any.
             */
            lastLoginAt?: string | null;
            /**
             * Format: date-time
             * @description When the account was created (UTC).
             */
            createdAt: string;
            /**
             * Format: uuid
             * @description The account that created it (the inviter), if recorded.
             */
            createdBy?: string | null;
        };
        /** @description An account in the user list. Never contains a password, token, hash, security stamp or lockout counter. */
        "LearningPlatform.Contracts.Identity.UserSummaryResponse": {
            /**
             * Format: uuid
             * @description The account id.
             */
            id: string;
            /** @description The sign-in email address. */
            email: string;
            /** @description The account's name. */
            fullName: string;
            /** @description The role name. */
            role: string;
            /** @description The stored status (`Active`, `Suspended`, `Blocked`, `Disabled`). */
            status: string;
            /**
             * Format: date-time
             * @description When a suspension ends (UTC); afterwards the account can be used although the status stays `Suspended`.
             */
            suspendedUntil?: string | null;
            /** @description Whether the email address is confirmed (set by accepting the invitation). */
            emailConfirmed: boolean;
            /** @description The invitation has not been accepted yet (no password, email not confirmed). */
            invitationPending: boolean;
            /**
             * Format: date-time
             * @description The last successful sign-in (UTC), if any.
             */
            lastLoginAt?: string | null;
            /**
             * Format: date-time
             * @description When the account was created (UTC).
             */
            createdAt: string;
        };
        /** @description A language the platform can be used in. */
        "LearningPlatform.Contracts.Platform.LanguageResponse": {
            /** @description BCP 47 code, e.g. `bn`. */
            code: string;
            /** @description Name in English, e.g. `Bangla`. */
            englishName: string;
            /** @description Name in the language itself, e.g. `বাংলা`. */
            nativeName: string;
        };
        /** @description Platform localization settings. */
        "LearningPlatform.Contracts.Platform.LocalizationSettingsResponse": {
            /** @description Platform default language code (`bn` or `en`), used when the visitor has no preference. */
            defaultLanguage: string;
            /** @description Enabled languages, in display order. */
            languages: components["schemas"]["LearningPlatform.Contracts.Platform.LanguageResponse"][];
        };
        /** @description Result of a single dependency check. */
        "LearningPlatform.Contracts.System.HealthCheckResponse": {
            /** @description Check name. */
            name: string;
            status: components["schemas"]["LearningPlatform.Contracts.System.HealthState"];
            /**
             * Format: double
             * @description Time taken by the check, in milliseconds.
             */
            durationMs: number;
        };
        /**
         * @description Sanitized health report: overall state plus one entry per dependency. It never contains
         *     connection details, exception messages or configuration values.
         */
        "LearningPlatform.Contracts.System.HealthReportResponse": {
            status: components["schemas"]["LearningPlatform.Contracts.System.HealthState"];
            /**
             * Format: double
             * @description Time taken to run all checks, in milliseconds.
             */
            totalDurationMs: number;
            /** @description One entry per dependency check (for example `postgres`, `redis`). */
            checks: components["schemas"]["LearningPlatform.Contracts.System.HealthCheckResponse"][];
        };
        /**
         * @description Health of a component or of the whole API.
         * @enum {string}
         */
        "LearningPlatform.Contracts.System.HealthState": "Healthy" | "Degraded" | "Unhealthy";
        /** @description Basic, non-sensitive information about the running API. */
        "LearningPlatform.Contracts.System.SystemInfoResponse": {
            /** @description Service name. */
            name: string;
            /** @description Build version of the API assembly. */
            version: string;
            /**
             * Format: date-time
             * @description Current server time in UTC.
             */
            serverTimeUtc: string;
        };
        "Microsoft.AspNetCore.Mvc.ProblemDetails": {
            type?: string | null;
            title?: string | null;
            /** Format: int32 */
            status?: number | null;
            detail?: string | null;
            instance?: string | null;
        } & {
            [key: string]: unknown;
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
}
export type $defs = Record<string, never>;
export type operations = Record<string, never>;
