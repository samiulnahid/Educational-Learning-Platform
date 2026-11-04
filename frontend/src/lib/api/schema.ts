// GENERATED FILE: do not edit by hand. Regenerate with `npm run api:types` (frontend/).
// Source: the API's OpenAPI document (/swagger/v1/swagger.json).

export interface paths {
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
}
export type webhooks = Record<string, never>;
export interface components {
    schemas: {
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
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
}
export type $defs = Record<string, never>;
export type operations = Record<string, never>;
