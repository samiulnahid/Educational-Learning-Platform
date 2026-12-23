// GENERATED FILE: do not edit by hand. Regenerate with `npm run api:types` (frontend/).
// Source: the API's OpenAPI document (/swagger/v1/swagger.json).

export interface paths {
    "/api/v1/academic/subjects/{parentId}/chapters": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The chapters of a subject in display order (filters: status, missing language). */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                    Status?: string;
                    MissingLanguage?: string;
                };
                header?: never;
                path: {
                    parentId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
        /** Creates a Draft chapter at the end of the subject's list (422 when the subject is archived or holds 100). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    parentId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subjects/{parentId}/chapters/order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Rewrites the order of the subject's chapters; the answer is the new list. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    parentId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
                /** @description Not Found */
                404: {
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
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/chapters/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One chapter with its translations and ancestors. */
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
        /** Soft-deletes a never-published Draft chapter without children (`204`); never a hard delete. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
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
                /** @description Bad Request */
                400: {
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
                /** @description Conflict */
                409: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/chapters/{id}/translations/{languageCode}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Adds (no version) or replaces (its version) the translation of one enabled language. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        post?: never;
        /** Removes one translation (its version in the query); a required one of a Published chapter cannot be removed. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/chapters/{id}/publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft → Published (not under an archived subject). Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/chapters/{id}/unpublish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Published → Draft. Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/chapters/{id}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft or Published → Archived (a Published chapter also needs `academic.publish`, else 403). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/chapters/{id}/restore": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archived → Draft (not under an archived subject). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/chapters/{parentId}/topics": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The topics of a chapter in display order (filters: status, missing language). */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                    Status?: string;
                    MissingLanguage?: string;
                };
                header?: never;
                path: {
                    parentId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
        /** Creates a Draft topic at the end of the chapter's list (422 when the chapter is archived or holds 100). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    parentId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/chapters/{parentId}/topics/order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Rewrites the order of the chapter's topics; the answer is the new list. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    parentId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
                /** @description Not Found */
                404: {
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
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/topics/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One topic with its translations and ancestors. */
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
        /** Soft-deletes a never-published Draft topic without children (`204`); never a hard delete. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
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
                /** @description Bad Request */
                400: {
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
                /** @description Conflict */
                409: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/topics/{id}/translations/{languageCode}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Adds (no version) or replaces (its version) the translation of one enabled language. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        post?: never;
        /** Removes one translation (its version in the query); a required one of a Published topic cannot be removed. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/topics/{id}/publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft → Published (not under an archived chapter). Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/topics/{id}/unpublish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Published → Draft. Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/topics/{id}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft or Published → Archived (a Published topic also needs `academic.publish`, else 403). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/topics/{id}/restore": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archived → Draft (not under an archived chapter). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/topics/{parentId}/subtopics": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The subtopics of a topic in display order (filters: status, missing language). */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                    Status?: string;
                    MissingLanguage?: string;
                };
                header?: never;
                path: {
                    parentId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
        /** Creates a Draft subtopic at the end of the topic's list (422 when the topic is archived or holds 100). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    parentId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/topics/{parentId}/subtopics/order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Rewrites the order of the topic's subtopics; the answer is the new list. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    parentId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
                /** @description Not Found */
                404: {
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
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/subtopics/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One subtopic with its translations and ancestors. */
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
        /** Soft-deletes a never-published Draft subtopic without children (`204`); never a hard delete. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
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
                /** @description Bad Request */
                400: {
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
                /** @description Conflict */
                409: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/subtopics/{id}/translations/{languageCode}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Adds (no version) or replaces (its version) the translation of one enabled language. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        post?: never;
        /** Removes one translation (its version in the query); a required one of a Published subtopic cannot be removed. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/subtopics/{id}/publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft → Published (not under an archived topic). Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subtopics/{id}/unpublish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Published → Draft. Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subtopics/{id}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft or Published → Archived (a Published subtopic also needs `academic.publish`, else 403). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subtopics/{id}/restore": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archived → Draft (not under an archived topic). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/editions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The curriculum editions (one provisional NCTB Bangla Version edition in L1), ordered by code. */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.CurriculumEditionResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/academic/classes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The classes in grade order with their non-deleted subjects by status (optionally of one edition). */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                    EditionId?: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.ClassSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/audit-logs": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Audit events, newest first (`occurred_at DESC, id DESC`), summary fields only (no IP address, user agent,
         *     correlation id, changes or metadata). Filters (exact, combined with AND): `action`, `outcome`,
         *     `actorUserId`, `entityType`, `entityId` (requires `entityType`), `from` and `to`
         *     (UTC, inclusive, `from ≤ to`). `pageSize` 1–100 (default 20). Cursor pagination (the approved
         *     exception to `PagedResponse`): pass `nextCursor` with the same filters for the next page; it is
         *     integrity-protected, bound to the filters and valid for 24 hours. `400 validation.failed` for invalid
         *     filters; `400 audit.cursor_invalid` for a malformed, changed, mismatched or expired cursor; `403`
         *     without `audit.read`.
         */
        get: {
            parameters: {
                query?: {
                    /** @description Items per page: 1–100 (default 20). */
                    PageSize?: number;
                    /** @description The previous page's `nextCursor`; valid only with the same filters and for a limited time. */
                    Cursor?: string;
                    /** @description Exact action code, e.g. `identity.role_permissions_changed`. */
                    Action?: string;
                    /** @description `Success` or `Failure`. */
                    Outcome?: string;
                    /** @description The acting user's id. */
                    ActorUserId?: string;
                    /** @description Exact entity type, e.g. `user` or `role`. */
                    EntityType?: string;
                    /** @description Exact entity id; requires LearningPlatform.Contracts.Audit.AuditLogListRequest.EntityType. */
                    EntityId?: string;
                    /** @description Earliest time, inclusive (UTC, ISO 8601 with `Z`). */
                    From?: string;
                    /** @description Latest time, inclusive (UTC, ISO 8601 with `Z`); not before LearningPlatform.Contracts.Audit.AuditLogListRequest.From. */
                    To?: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Audit.AuditLogPageResponse"];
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
    "/api/v1/audit-logs/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * One audit event with every recorded field, including the IP address, user agent, correlation id, changes and
         *     metadata. Email addresses inside changes and metadata are masked (`a***@example.com`); the stored event
         *     is not changed. `404 audit.log.not_found` for an unknown id; `403` without `audit.read`.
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Audit.AuditLogDetailResponse"];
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
         *
         *     SuperAdmin (S2.5): a correct password creates no session. The answer is `202` with
         *     LearningPlatform.Contracts.Identity.TwoFactorChallengeResponse (`step``verify` or `setup`) and only the HttpOnly
         *     `lp_2fa` cookie (5 minutes, single use); no `lp_at`/`lp_rt` are set.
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
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorChallengeResponse"];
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/assets": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The files of a version the caller may see, oldest first. */
        get: {
            parameters: {
                query?: {
                    /** @description 1-based page number. */
                    Page?: number;
                    /** @description Items per page (1–100). */
                    PageSize?: number;
                };
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Content.ContentAssetResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
        /**
         * Uploads one file to the caller's own Draft: `multipart/form-data` with exactly one file part named
         *     `file`. The body is streamed to storage and checked on the way; nothing is buffered whole.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentAssetResponse"];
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/assets/{assetId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Streams one file as an attachment (its stored type; never inline, never cached). */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                    assetId: string;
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
                    content?: never;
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
        put?: never;
        post?: never;
        /** Removes a file from the caller's own Draft. */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                    assetId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/items": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The items of one anchor (Class, Subject, Chapter, Topic or Subtopic) with at least one version the caller may see. */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    ContentType?: string;
                    Kind?: string;
                    AnchorId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Content.ContentItemSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
            };
        };
        put?: never;
        /** Creates a TextNote item with its first Draft version (the anchor need not be published yet). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateTextNoteRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateTextNoteRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.CreateTextNoteRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/items/{itemId}/versions/{versionId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * One version of an item with its full text (title and body in every language), review decisions and file metadata.
         *     The same read rules as the item: any content permission, the class scope, and only a version the caller may see;
         *     a version of another item, or one the caller may not see, is `404 content.version.not_found`.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionResponse"];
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
        /** Replaces the translations of the caller's own Draft. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveTextNoteDraftRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveTextNoteDraftRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.SaveTextNoteDraftRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/items/{itemId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * One item with the versions the caller may see: every version's metadata, languages and review decisions; the full
         *     text (`translations`) only for the open (Draft or Submitted) and the Published version, `null` otherwise.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
    "/api/v1/content/items/{itemId}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archives the item (final): only without a Draft, Submitted or Published version. */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ArchiveContentItemRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ArchiveContentItemRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ArchiveContentItemRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/preview": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * C.2: sets or clears the item's free-preview designation (the item's version token is required). Setting it needs a
         *     Published version on a publishable anchor (`422 content.preview.not_published`,
         *     `content.anchor.not_published`, `content.anchor.edition_not_active`); the same value again changes nothing.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.SetContentPreviewRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.SetContentPreviewRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.SetContentPreviewRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/items/{itemId}/versions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** A new Draft version copied from a visible earlier version (the item's version token is required). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateContentVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateContentVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.CreateContentVersionRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/submit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft → Submitted (the author; a translation in the platform default language is required). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/retract": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Submitted → Retracted (the author, before a review decision; final). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/request-revision": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Submitted → RevisionRequested with a comment (a reviewer who is not the author). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.RequestContentRevisionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.RequestContentRevisionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.RequestContentRevisionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/approve-and-publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Submitted → Published in one step (OB-38): a reviewer who is not the author; the anchor and every ancestor must
         *     be published and the edition Active. A previous Published version becomes Superseded.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/withdraw": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Published → Withdrawn with a category and a reason (OB-40; no automatic restore). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.WithdrawContentRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.WithdrawContentRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.WithdrawContentRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/restore": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Superseded → Published again with a reason, only while nothing is published (a reviewer who is not the author). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.RestoreContentRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.RestoreContentRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.RestoreContentRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/items/{itemId}/versions/{versionId}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft or Retracted → Archived (the author; final). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The lessons of the academic item that the caller may see, first to last, and the order token. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    anchorKind: string;
                    anchorId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentLessonOrderResponse"];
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
    "/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons/order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Puts those lessons in a new order: `itemIds` lists every one of them exactly once (<c>422
         *     content.order.items_mismatch</c> otherwise) and `version` is the token read with them (<c>409
         *     content.order.conflict</c> when the order or the set changed since). The same order again changes nothing.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    anchorKind: string;
                    anchorId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ReorderContentLessonsRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ReorderContentLessonsRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ReorderContentLessonsRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentLessonOrderResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/videos": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Creates a Video item with its first Draft version (title and description translations). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateVideoRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateVideoRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.CreateVideoRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
    "/api/v1/content/videos/{itemId}/versions/{versionId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Replaces the title and description translations of the caller's own Draft (the version's token is required). */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveVideoDraftRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveVideoDraftRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.SaveVideoDraftRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/videos/{itemId}/versions/{versionId}/upload": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Reserves a new video for the caller's own Draft (the version's token is required) and answers its one-time upload
         *     address; the new video replaces the Draft's earlier one. A second request while one is still being reserved is
         *     `409 content.video.upload_in_progress`. The upload limits are the platform's (defaults 2 GB, 60 minutes); the
         *     request names the file's exact size (L3.2a: the resumable upload is created for it), and a file over the limit is
         *     `400 content.video.too_large` before the provider is asked.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ReserveVideoUploadRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.ReserveVideoUploadRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.ReserveVideoUploadRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVideoUploadResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/content/videos/{itemId}/versions/{versionId}/refresh": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Asks the provider for the processing status of the version's video and records a change (audited). Any content
         *     permission; the version must be visible to the caller. A finished video answers its recorded status.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVideoResponse"];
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
    "/api/v1/content/videos/{itemId}/versions/{versionId}/video": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        post?: never;
        /** Removes the video of the caller's own Draft (the video record is kept for the provider clean-up). */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/videos/{itemId}/versions/{versionId}/preview": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * A short-lived staff preview of the version's Ready video (any content permission; the version must be visible to
         *     the caller, so a reviewer previews exactly what was submitted). Not a Student playback.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentVideoPreviewResponse"];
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
    "/api/v1/content/cq-questions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Creates a CqQuestion item with its first Draft version (label and stem translations, difficulty, tags, parts). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateCqQuestionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateCqQuestionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.CreateCqQuestionRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/cq-questions/{itemId}/versions/{versionId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Replaces the whole CQ of the caller's own Draft (the version's token is required). Another content type is <c>422
         *     content.item.wrong_content_type</c>. Whether every part has a prompt and a model answer in the platform default
         *     language is checked at submit (`422 content.cq_question.incomplete`).
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveCqQuestionDraftRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveCqQuestionDraftRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.SaveCqQuestionDraftRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/tests/{testId}/grading": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The grading queue of one test (`exam.grade` or `exam.manage`): every finished attempt with its grader
         *     and progress, never the Student's identity. Attempts past their deadline are finished first.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestGradingResponse"];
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
    "/api/v1/grading/attempts/{attemptId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One attempt's CQ answers with prompts, model answers and marking guides, for its assigned grader only (`403 assessment.grading.not_assigned`). */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.GradingAttemptResponse"];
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
    "/api/v1/grading/attempts/{attemptId}/claim": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Claims a finished attempt with CQ answers for the caller (idempotent for its grader). <c>422
         *     assessment.grading.attempt_not_finished</c>, `assessment.grading.no_cq`, `assessment.grading.own_cq` or
         *     `assessment.grading.released`; `409 assessment.grading.already_assigned`.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.GradingAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/grading/attempts/{attemptId}/unassign": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Releases the attempt's grader assignment (its grader, or an `exam.manage` holder); the grades given stay.
         *     Answers with the test's grading queue.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestGradingResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/grading/attempts/{attemptId}/parts/{partId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Grades (or regrades) one sub-question of the attempt, by its assigned grader. <c>400
         *     assessment.grading.invalid_grade</c> for marks outside 0..maximum or a comment over 2,000 characters.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
                    partId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.GradeCqPartRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.GradeCqPartRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.GradeCqPartRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.GradingAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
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
    "/api/v1/permissions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Every permission in catalog order with its stable code, group and whether SuperAdmin may grant it to
         *     AcademicAdmin or Marketing. Labels are translated by the interface, keyed by the code. Requires
         *     `roles.manage`.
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.PermissionResponse"][];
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
    "/api/v1/content/questions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Creates an McqQuestion item with its first Draft version (label and stem translations, difficulty, tags, options, explanations). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateMcqQuestionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.CreateMcqQuestionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.CreateMcqQuestionRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/questions/{itemId}/versions/{versionId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Replaces the whole question of the caller's own Draft (the version's token is required). A TextNote is <c>422
         *     content.item.wrong_content_type</c>. Whether every option has the platform default language is checked at submit
         *     (`422 content.question.incomplete`).
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    versionId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveMcqQuestionDraftRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Content.SaveMcqQuestionDraftRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Content.SaveMcqQuestionDraftRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.ContentItemDetailResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/content/questions/{itemId}/duplicates": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * OB-41: other questions of the class whose stem is exactly the same text (per language; case, spacing and Unicode
         *     form ignored) as this item's newest visible version. A warning only: nothing is merged or blocked. Any content
         *     permission; class scope.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.QuestionDuplicateResponse"][];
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
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/quizzes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The quizzes of one anchor (every status), newest first, each rule with the number of published questions that match it now. */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    AnchorId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.QuizResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
            };
        };
        put?: never;
        /** Creates a Draft quiz (the anchor need not be published yet; publishing checks it). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.CreateQuizRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.CreateQuizRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.CreateQuizRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/quizzes/{quizId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
        /**
         * Replaces the texts and rules of a Draft quiz (`422 assessment.quiz.not_editable` otherwise). Only the quiz's
         *     author: anyone else, SuperAdmin included, receives `403 assessment.quiz.author_only`.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.UpdateQuizRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.UpdateQuizRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.UpdateQuizRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/quizzes/{quizId}/publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Publishes a Draft: the review step. The caller must be a different `quiz.manage` holder than the quiz's author;
         *     the author, SuperAdmin included, receives `422 assessment.quiz.self_publish_forbidden`. The caller is recorded
         *     as the quiz's publisher (`publishedBy`) until it is unpublished or archived, so every republish needs a
         *     reviewer again. The anchor must be publishable, a title must exist in the platform default language and the
         *     published question pool must fill the rules now (`422 assessment.quiz.not_enough_questions`).
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/quizzes/{quizId}/unpublish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Returns a Published quiz to Draft (its preview designation and its publisher are cleared; submitted results stay). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/quizzes/{quizId}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archives the quiz (final; its publisher is cleared; its attempts and results stay). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/quizzes/{quizId}/preview": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Sets (Published quizzes only) or clears the free-preview designation. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetQuizPreviewRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetQuizPreviewRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetQuizPreviewRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/roles": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The four roles in their fixed order with the permissions each holds now: SuperAdmin all (not editable),
         *     AcademicAdmin and Marketing their stored permissions (editable), Student none (not editable). Requires
         *     `roles.manage`.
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RoleResponse"][];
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
    "/api/v1/roles/{id}/permissions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Replaces the complete permission set of AcademicAdmin or Marketing (N3). `200` with the role and the
         *     permissions it holds now, also when nothing changed (then nothing is written or audited, R4). A change is
         *     audited as `identity.role_permissions_changed` with the added and removed codes, in the same transaction,
         *     and applies on the role's next request. `400 validation.failed` for a missing list, an unknown code or a
         *     duplicate; `403` without `roles.manage`; `404 identity.role.not_found`;
         *     `422 identity.role.superadmin_protected`, `identity.role.not_editable` (Student),
         *     `identity.role.permission_not_delegable` (a SuperAdmin-only permission) or
         *     `identity.role.permission_not_delegable_to_role` (a permission the per-role delegation policy does not allow
         *     for this role, OB-59: for example `academic.manage` for Marketing). Requires a frontend Origin and a CSRF
         *     token.
         */
        put: {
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.UpdateRolePermissionsRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.UpdateRolePermissionsRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.UpdateRolePermissionsRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RoleResponse"];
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/academic/classes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The signed-in Student's approved classes in grade order; an empty list without approved access. */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentClassResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/academic/classes/{classId}/subjects": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The visible subjects of an approved class in display order; `404` for any other class. */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                };
                header?: never;
                path: {
                    classId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentSubjectResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/academic/subjects/{subjectId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** A visible subject of an approved class, with its class grade; `404` for any other subject. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    subjectId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.StudentSubjectDetailResponse"];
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
    "/api/v1/me/academic/subjects/{subjectId}/chapters": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The visible chapters of a visible subject in display order; `404` when the subject is not visible. */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                };
                header?: never;
                path: {
                    subjectId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentChapterResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/academic/chapters/{chapterId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** A visible chapter with its subject and class; `404` for any other chapter. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    chapterId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.StudentChapterDetailResponse"];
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
    "/api/v1/me/academic/chapters/{chapterId}/topics": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The visible topics of a visible chapter in display order, each with its visible subtopics (at most 100);
         *     `404` when the chapter is not visible.
         */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                };
                header?: never;
                path: {
                    chapterId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentTopicResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/content": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The published items of one Class, Subject, Chapter, Topic or Subtopic of an approved class, oldest first, each with
         *     its access (`Preview`, `Subscribed` or `Locked`) and title; `404 content.anchor.not_found`
         *     for an anchor that is not visible to the Student.
         */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    AnchorId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Content.StudentContentItemResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/content/items/{itemId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The published text of a free preview (or of an item covered by a subscription); <c>403
         *     content.subscription_required</c> for a locked item, `404 content.item.not_found` for anything not visible.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.StudentContentItemDetailResponse"];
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
    "/api/v1/me/content/items/{itemId}/files/{assetId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * L2.1: streams one file of the lesson's published version as an attachment (its stored type; never inline, never
         *     cached). `404 content.item.not_found` for a lesson that is not visible; `403 content.subscription_required`
         *     without an active entitlement (a free preview included: OB-7); `404 content.asset.not_found` for anything but
         *     a file of the published version; `503 content.asset.storage_unavailable` when storage is unavailable.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                    assetId: string;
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
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/content/items/{itemId}/video-playback": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * L3.2b-1: a short-lived address to watch the published video of a video lesson, opened by the browser in a new tab
         *     (decision P3). `404 content.item.not_found` for anything that is not a visible published video lesson of an
         *     approved class; `403 content.subscription_required` without an active entitlement (a free preview never
         *     unlocks a video, P4); `422 content.video.playback_not_ready` when its video is not Ready;
         *     `503 content.video.provider_unavailable` when the provider is not configured or does not answer;
         *     `429 rate_limit.exceeded` over 20 requests per Student or 5 per Student and lesson in a minute (P5; every
         *     request counts, and a violation is recorded as a security event). Never cached. The address is never logged.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Content.StudentVideoPlaybackResponse"];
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
    "/api/v1/me/mistakes/summary": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The open, resolved and revisable mistakes of every approved class, in grade order. */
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentMistakeSummaryResponse"];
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
    "/api/v1/me/mistakes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The mistakes of one approved class, latest wrong answer first; `status`: `Open` or `Resolved`. */
        get: {
            parameters: {
                query?: {
                    ClassId?: string;
                    Status?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentMistakeResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/revision-attempts": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Starts revision practice of an approved class (open mistakes that can be practised now, picked at random), or
         *     resumes the Student's unsubmitted one. `422 assessment.revision.no_questions` when none can be practised.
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StartRevisionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StartRevisionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.StartRevisionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentRevisionAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/me/revision-attempts/{attemptId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One of the Student's revision attempts: questions and options before submission; answers, grades, key and explanations after. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentRevisionAttemptResponse"];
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
    "/api/v1/me/revision-attempts/{attemptId}/submit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Submits every answer at once; graded on the server and final (`409 assessment.revision.already_submitted` afterwards). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentRevisionAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/me/progress": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The totals of each approved class in grade order (an empty list without an approved class). */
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentProgressSummaryResponse"];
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
    "/api/v1/me/progress/classes/{classId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** An approved class: its totals and those of its visible subjects, chapters and topics in display order. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    classId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentClassProgressResponse"];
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
    "/api/v1/me/attempts": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The Student's quiz and test attempts, newest first; `kind` (`Quiz` or `Test`) and `classId` filter. */
        get: {
            parameters: {
                query?: {
                    Kind?: string;
                    ClassId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentAttemptHistoryItemResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/quizzes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The published quizzes of one visible anchor of an approved class, oldest first, with access and the Student's progress. */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    AnchorId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentQuizResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/quizzes/{quizId}/attempts": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Starts an attempt (questions picked and shuffled now, options shuffled per question) or resumes the Student's
         *     InProgress attempt of the quiz. `409 assessment.attempt.questions_changed` when a picked question was withdrawn
         *     meanwhile (try again).
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    quizId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/me/quiz-attempts/{attemptId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One of the Student's attempts: questions and options before submission; the answers, grades, key and explanations after. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizAttemptResponse"];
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
    "/api/v1/me/quiz-attempts/{attemptId}/submit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Submits every answer at once; graded on the server and final (`409 assessment.attempt.already_submitted`
         *     afterwards). An answer naming an unknown question or option is `400 assessment.attempt.invalid_answer`.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/me/tests": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The published tests of one visible anchor of an approved class, by opening time, with state, access and the Student's attempts. */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    AnchorId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentTestResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/tests/upcoming": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * L9a: the tests of every approved class that are open now or open within the next 14 days, by opening time, with the
         *     same state, access and results rule as the anchor list. Never a question or an unreleased result.
         */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentTestResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/tests/{testId}/attempts": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Starts an attempt (questions and options shuffled for this attempt) or resumes the Student's InProgress one.
         *     `422 assessment.test.not_open`, `assessment.test.closed` or `assessment.test.attempt_limit_reached`
         *     when no attempt may start; `409 assessment.test.questions_changed` when a question was withdrawn or corrected.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/me/test-attempts/{attemptId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One of the Student's attempts: the questions and saved answers while InProgress; the results once released. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestAttemptResponse"];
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
    "/api/v1/me/test-attempts/{attemptId}/answers/{position}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Saves the selection of one question (an empty list clears it) before the deadline. <c>409
         *     assessment.test_attempt.finished</c> once the attempt has finished or its deadline has passed;
         *     `400 assessment.test_attempt.invalid_answer` for a position or option not of the attempt.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
                    position: number;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SaveTestAnswerRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SaveTestAnswerRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SaveTestAnswerRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestAttemptResponse"];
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
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Content Too Large */
                413: {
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
    "/api/v1/me/test-attempts/{attemptId}/cq-answers/{position}/parts/{partId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * L6.3: autosaves the typed answer to one sub-question of a CQ question (plain text, at most 5,000 characters after
         *     trimming; empty or null clears it) before the deadline. `409 assessment.test_attempt.finished` once the
         *     attempt has finished or its deadline has passed; `400 assessment.test_attempt.invalid_cq_answer` for a
         *     position or part not of the attempt or a too-long answer.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
                    position: number;
                    partId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SaveTestCqAnswerRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SaveTestCqAnswerRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SaveTestCqAnswerRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestAttemptResponse"];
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
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["Microsoft.AspNetCore.Mvc.ProblemDetails"];
                    };
                };
                /** @description Content Too Large */
                413: {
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
    "/api/v1/me/test-attempts/{attemptId}/submit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Finishes the attempt with its saved answers (`409 assessment.test_attempt.finished` when already finished). */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    attemptId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestAttemptResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/me/bookmarks": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The Student's bookmarks in the approved classes (or one: `classId`), newest first; `kind`: `Lesson`, `Quiz` or `Test`. */
        get: {
            parameters: {
                query?: {
                    ClassId?: string;
                    Kind?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.StudentTools.StudentBookmarkResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/bookmarks/{kind}/{targetId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** Whether the Student has bookmarked the lesson, quiz or test. */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    kind: string;
                    targetId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.StudentTools.StudentBookmarkStatusResponse"];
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
        /**
         * Bookmarks a lesson, quiz or test visible in an approved class (a Locked one too); idempotent. `404` (the
         *     target's own not-found code) when it is not visible; `422 student_tools.bookmark.limit_reached` at 1,000.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    kind: string;
                    targetId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.StudentTools.StudentBookmarkResponse"];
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
        post?: never;
        /** Removes the bookmark (removing one that does not exist succeeds too); `404` for a bookmark of a class no longer approved. */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    kind: string;
                    targetId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/bookmarks/{bookmarkId}": {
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
         * Removes one of the Student's own bookmarks by its id, whatever its target's state or class (a placeholder of a class
         *     no longer approved included). Nothing of the target is read or opened; nothing to remove, or another Student's id,
         *     is `204` too, so the answer reveals nothing.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    bookmarkId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/notes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The Student's lesson notes, last changed first: every note they hold, or those of one approved class (`classId`).
         *     A note of a class no longer approved is a bare placeholder (no text, lesson or class) that can only be deleted by id.
         */
        get: {
            parameters: {
                query?: {
                    ClassId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.StudentTools.StudentNoteResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
    "/api/v1/me/notes/{itemId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The Student's note on a lesson; `204` when they have none they may read (none at all, or one in a class no
         *     longer approved). Only the Student's own notes are consulted, so the answer says nothing about the lesson.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.StudentTools.StudentNoteResponse"];
                    };
                };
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
        /**
         * Creates the note on a lesson visible in an approved class (no `version`) or replaces its text (the version last
         *     read; `409 student_tools.note.version_conflict` when stale). Plain text, 1–5,000 characters.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.StudentTools.SaveStudentNoteRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.StudentTools.SaveStudentNoteRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.StudentTools.SaveStudentNoteRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.StudentTools.StudentNoteResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        /** Deletes the Student's note on a lesson for good. */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/me/notes/by-id/{noteId}": {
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
         * Deletes one of the Student's own notes by its id for good, whatever its lesson's state or class (a placeholder of a
         *     class no longer approved included). Nothing of the lesson is read or opened; nothing to delete, or another Student's
         *     id, is `204` too, so the answer reveals nothing.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    noteId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/classes/{classId}/subjects": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** A class's subjects in display order (filters: edition, status, group, missing language). */
        get: {
            parameters: {
                query?: {
                    Page?: number;
                    PageSize?: number;
                    EditionId?: string;
                    Status?: string;
                    Group?: string;
                    MissingLanguage?: string;
                };
                header?: never;
                path: {
                    classId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
            };
        };
        put?: never;
        /**
         * Creates a Draft subject at the end of the class's list. `404` unknown class or edition; `409` code
         *     taken; `422` retired edition, groups below Class 9, or 100 subjects already.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    classId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateSubjectRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateSubjectRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.CreateSubjectRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/academic/classes/{classId}/subjects/order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Rewrites the order of the class's subjects of one edition; the answer is the new list. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    classId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderSubjectsRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderSubjectsRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.ReorderSubjectsRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/subjects/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One subject with its translations. */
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
        /** Changes the code and the groups (never the class or the edition). */
        put: {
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.UpdateSubjectRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.UpdateSubjectRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.UpdateSubjectRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        post?: never;
        /** Soft-deletes a never-published Draft without chapters (`204`); never a hard delete. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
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
                /** @description Bad Request */
                400: {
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
                /** @description Conflict */
                409: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/subjects/{id}/translations/{languageCode}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Adds (no version) or replaces (its version) the translation of one enabled language. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        post?: never;
        /** Removes one translation (its version in the query); a required one of a Published subject cannot be removed. */
        delete: {
            parameters: {
                query?: {
                    Version?: string;
                };
                header?: never;
                path: {
                    id: string;
                    LanguageCode: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
                /** @description Not Found */
                404: {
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/academic/subjects/{id}/publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft → Published. Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subjects/{id}/unpublish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Published → Draft. Requires `academic.manage` and `academic.publish`. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subjects/{id}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Draft or Published → Archived (a Published subject also needs `academic.publish`, else 403). */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/academic/subjects/{id}/restore": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archived → Draft. */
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicVersionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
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
    "/api/v1/tests": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The tests of one anchor (every status), newest first. */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    AnchorId?: string;
                    Page?: number;
                    PageSize?: number;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.TestResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]"];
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
            };
        };
        put?: never;
        /**
         * Creates a Draft test (the anchor need not be published yet; publishing checks it). Every question item must be an
         *     active MCQ question of the anchor's class (`422 assessment.test.question_invalid`).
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.CreateTestRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.CreateTestRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.CreateTestRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
    "/api/v1/tests/question-candidates": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The published MCQ questions at or below an anchor that a test of it may use, with their reservation. */
        get: {
            parameters: {
                query?: {
                    AnchorKind?: string;
                    AnchorId?: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestQuestionCandidateResponse"][];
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
    "/api/v1/tests/{testId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
        /**
         * Replaces the texts, schedule, attempt limit and questions of a Draft test (`422 assessment.test.not_editable`
         *     otherwise). Only the test's author: anyone else, SuperAdmin included, receives `403 assessment.test.author_only`.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.UpdateTestRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.UpdateTestRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.UpdateTestRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/tests/{testId}/publish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Publishes a Draft: the review step, by a different `exam.manage` holder than the author. Needs a publishable
         *     anchor, a title in the platform default language, a window that has not closed (<c>422
         *     assessment.test.window_passed</c>), and every question published at or below the anchor (<c>422
         *     assessment.test.question_unavailable</c>) and reserved for tests (`422 assessment.test.question_not_reserved`);
         *     pins each question's current published version.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/tests/{testId}/unpublish": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Back to Draft, only while no Student has started it (`422 assessment.test.has_attempts`); clears the pins, the
         *     preview designation and the publisher.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/tests/{testId}/release-results": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * L6.3 (L6-D17): releases the results of a test with CQ questions (final). Only once the window has closed (<c>422
         *     assessment.test.release_window_open</c>) and every CQ answer is graded (`422 assessment.test.release_ungraded`);
         *     an MCQ-only test releases at its close (`422 assessment.test.release_not_needed`); <c>409
         *     assessment.test.already_released</c> when released.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/tests/{testId}/archive": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Archives the test (final); its attempts and results stay. */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestActionRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
                /** @description Conflict */
                409: {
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
    "/api/v1/tests/{testId}/preview": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /** Sets (Published tests only) or clears the free-preview designation. */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    testId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetTestPreviewRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetTestPreviewRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetTestPreviewRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"];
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
                /** @description Conflict */
                409: {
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/tests/question-reservations/{itemId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Reserves an MCQ question for tests (never offered in practice quizzes) or releases it. A release is refused while a
         *     published test whose window has not closed uses it (`422 assessment.reservation.in_use`).
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    itemId: string;
                };
                cookie?: never;
            };
            requestBody?: {
                content: {
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetQuestionReservationRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetQuestionReservationRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Assessment.SetQuestionReservationRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Assessment.QuestionReservationResponse"];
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/v1/auth/2fa/verify": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Completes a SuperAdmin sign-in with the 6-digit code (`code`) or one recovery code (`recoveryCode`),
         *     exactly one of them. `200`: the `/me` answer, the `lp_at` and `lp_rt` cookies, and the challenge
         *     cookie cleared; after a recovery code every other session of the user has ended. `400 auth.two_factor_invalid`:
         *     the code was not accepted (counted toward lockout); a fresh challenge cookie (same expiry) lets the user try again.
         *     `400 auth.two_factor_challenge_invalid`: sign in again (no usable challenge, expired, used, locked out, or the
         *     account changed). 10 requests per IP per minute.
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest"];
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
    "/api/v1/me/2fa/setup": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * The mandatory enrollment's first step (S2.5-2), with the `setup` challenge of a SuperAdmin without 2FA:
         *     a new secret for the authenticator app (`secret`, `otpAuthUri`), shown only in this answer, and a fresh
         *     challenge cookie (same expiry). Calling it again replaces the secret. `400 auth.two_factor_challenge_invalid`
         *     otherwise. 10 requests per IP per minute.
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorSetupResponse"];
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
    "/api/v1/me/2fa/enable": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Finishes the enrollment with the first code of the new secret. `200`: 2FA is enabled, every session of the
         *     account has ended (S2.5-9), and the 10 one-time recovery codes are in this answer only; then sign in again with the
         *     password and a new code. `400 auth.two_factor_invalid`: wrong code (counted toward lockout), try again with
         *     the fresh challenge cookie. `400 auth.two_factor_challenge_invalid`: sign in again. 10 requests per IP per minute.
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorEnableRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorEnableRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.TwoFactorEnableRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RecoveryCodesResponse"];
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
    "/api/v1/me/2fa/recovery-codes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Replaces all recovery codes of the signed-in SuperAdmin (S2.5-8): requires the password and a current code.
         *     `200`: the 10 new codes (this answer only); every earlier code stops working. `400 auth.password_incorrect`
         *     or `400 auth.two_factor_invalid` (both counted toward lockout); `401` without a valid session.
         *     10 requests per IP per minute.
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RegenerateRecoveryCodesRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.RegenerateRecoveryCodesRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.RegenerateRecoveryCodesRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.RecoveryCodesResponse"];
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
    "/api/v1/users/{id}/class-access": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * An account's stored class access (S4.3, SZ-04): the class assignments of an AcademicAdmin or Marketing account, or
         *     the approved classes of a Student, in grade order. Stored access gives class scope only while the account is usable
         *     (active, not deleted; a Student also needs a confirmed email). Requires `users.manage-class-access`
         *     (SuperAdmin only). `404 identity.user.not_found` for an unknown or deleted account;
         *     `422 identity.class_access.superadmin_implicit` for a SuperAdmin account (every class, without rows).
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
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.UserClassAccessResponse"];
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
        /**
         * Replaces an account's complete class set (S4.3, S4-D10): AcademicAdmin and Marketing assignments, or a Student's
         *     approved class access (added classes are approved, removed ones revoked; revoking the primary class clears it). An
         *     empty list removes every class. The change applies from the account's next request and is audited
         *     (`identity.class_access_changed` or `identity.student_class_access_changed`) in the same transaction; a
         *     request that changes nothing writes nothing. `200` with the new set. `400 validation.failed` (missing list,
         *     unknown or duplicate class, too many); `403` without `users.manage-class-access` (SuperAdmin only, never
         *     delegable); `404 identity.user.not_found`; `422 identity.class_access.superadmin_implicit` (including the
         *     caller's own account) or `identity.class_access.role_not_eligible`. Requires a frontend Origin and a CSRF token.
         */
        put: {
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
                    "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.ReplaceClassAccessRequest"];
                    "text/json": components["schemas"]["LearningPlatform.Contracts.Identity.ReplaceClassAccessRequest"];
                    "application/*+json": components["schemas"]["LearningPlatform.Contracts.Identity.ReplaceClassAccessRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["LearningPlatform.Contracts.Identity.UserClassAccessResponse"];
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
        post?: never;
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
        /** @description An ancestor of an item (empty for subjects: a class is not an item). */
        "LearningPlatform.Contracts.Academic.AcademicAncestorResponse": {
            kind: string;
            /** Format: uuid */
            id: string;
            name?: string | null;
        };
        /** @description An academic item with its translations and publishing times. */
        "LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse": {
            node: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse"];
            translations: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicTranslationResponse"][];
            /** Format: date-time */
            publishedAt?: string | null;
            /** Format: date-time */
            firstPublishedAt?: string | null;
            ancestors: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicAncestorResponse"][];
        };
        /**
         * @description An academic item in an admin list. `Name` is shown in the interface language, else the platform default,
         *     else the edition's primary language, else any existing translation (`IsNameFallback` when it is not the
         *     interface language; `null` without any translation). `Visibility` is `Visible`,
         *     `HiddenByAncestor` or `NotPublished`. `Version` is opaque: send it back unchanged.
         */
        "LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse": {
            /** Format: uuid */
            id: string;
            kind: string;
            /** Format: uuid */
            parentId?: string | null;
            /** Format: uuid */
            classId: string;
            /** Format: uuid */
            editionId: string;
            code?: string | null;
            groups: string[];
            /** Format: int32 */
            displayOrder: number;
            status: string;
            visibility: string;
            name?: string | null;
            nameLanguage?: string | null;
            isNameFallback: boolean;
            translationLanguages: string[];
            missingLanguages: string[];
            requiredMissing: string[];
            /** Format: int32 */
            childCount: number;
            version: string;
            /** Format: date-time */
            createdAt: string;
            /** Format: date-time */
            updatedAt?: string | null;
        };
        /** @description One item of a reorder: its id and current version. */
        "LearningPlatform.Contracts.Academic.AcademicReorderItem": {
            /** Format: uuid */
            id: string;
            version: string;
        };
        /** @description One translation in a create request. */
        "LearningPlatform.Contracts.Academic.AcademicTranslationInput": {
            languageCode: string;
            name: string;
            description?: string | null;
        };
        /** @description One content translation; `Version` is the translation's own opaque version. */
        "LearningPlatform.Contracts.Academic.AcademicTranslationResponse": {
            languageCode: string;
            name: string;
            description?: string | null;
            version: string;
        };
        /** @description The item's current version, for lifecycle operations. */
        "LearningPlatform.Contracts.Academic.AcademicVersionRequest": {
            version: string;
        };
        /** @description One of the fixed classes 5–12. Its name is an interface label by grade. */
        "LearningPlatform.Contracts.Academic.ClassSummaryResponse": {
            /** Format: uuid */
            id: string;
            /** Format: int32 */
            grade: number;
            supportsGroups: boolean;
            subjectCounts: components["schemas"]["LearningPlatform.Contracts.Academic.SubjectCountsResponse"];
        };
        /** @description A new Draft chapter, topic or subtopic at the end of its parent's list. */
        "LearningPlatform.Contracts.Academic.CreateAcademicNodeRequest": {
            translations: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicTranslationInput"][];
        };
        /** @description A new Draft subject at the end of its class's list. No group means common to every group. */
        "LearningPlatform.Contracts.Academic.CreateSubjectRequest": {
            /** Format: uuid */
            editionId: string;
            code: string;
            groups?: string[] | null;
            translations: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicTranslationInput"][];
        };
        /** @description A curriculum edition (reference data; written only by migrations). */
        "LearningPlatform.Contracts.Academic.CurriculumEditionResponse": {
            /** Format: uuid */
            id: string;
            code: string;
            label: string;
            board: string;
            stream: string;
            primaryLanguageCode: string;
            status: string;
            isProvisional: boolean;
            officialTitle?: string | null;
            /** Format: int32 */
            officialYear?: number | null;
        };
        /** @description Every non-deleted child of the parent (Archived ones included), in the new order. */
        "LearningPlatform.Contracts.Academic.ReorderAcademicNodesRequest": {
            items: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicReorderItem"][];
        };
        /** @description Every non-deleted subject of the class and edition (Archived ones included), in the new order. */
        "LearningPlatform.Contracts.Academic.ReorderSubjectsRequest": {
            /** Format: uuid */
            editionId: string;
            items: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicReorderItem"][];
        };
        /** @description Adds (no `Version`) or replaces (the translation's `Version`) one translation. */
        "LearningPlatform.Contracts.Academic.SaveAcademicTranslationRequest": {
            name: string;
            description?: string | null;
            version?: string | null;
        };
        /**
         * @description The name shown for a visible item, in the first available language of: the interface language, the platform
         *     default, the edition's primary language (decision B3; never another item's text). `Language` is the language
         *     of the shown text; `IsFallback` is true when it is not the interface language.
         */
        "LearningPlatform.Contracts.Academic.StudentAcademicTextResponse": {
            name: string;
            description?: string | null;
            language: string;
            isFallback: boolean;
        };
        /** @description One visible chapter, with its subject and class for the page heading and breadcrumb. */
        "LearningPlatform.Contracts.Academic.StudentChapterDetailResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            /** Format: uuid */
            subjectId: string;
            subjectText: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            classGrade: number;
        };
        /** @description A visible chapter in a subject's chapter list. */
        "LearningPlatform.Contracts.Academic.StudentChapterResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
        };
        /** @description One of the signed-in Student's approved classes. */
        "LearningPlatform.Contracts.Academic.StudentClassResponse": {
            /** Format: uuid */
            id: string;
            /** Format: int32 */
            grade: number;
        };
        /** @description One visible subject, with its class grade for the page heading and breadcrumb. */
        "LearningPlatform.Contracts.Academic.StudentSubjectDetailResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            classGrade: number;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            groups: string[];
        };
        /** @description A visible subject in a class's subject list; `Groups` only for Classes 9–12. */
        "LearningPlatform.Contracts.Academic.StudentSubjectResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            classId: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            groups: string[];
        };
        /** @description A visible subtopic (it and every ancestor are published). */
        "LearningPlatform.Contracts.Academic.StudentSubtopicResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
        };
        /**
         * @description A visible topic in a chapter's topic list, with its visible subtopics in display order (at most 100, the per-parent
         *     child limit of the academic structure).
         */
        "LearningPlatform.Contracts.Academic.StudentTopicResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            subtopics: components["schemas"]["LearningPlatform.Contracts.Academic.StudentSubtopicResponse"][];
        };
        /** @description Non-deleted subjects of a class by status. */
        "LearningPlatform.Contracts.Academic.SubjectCountsResponse": {
            /** Format: int32 */
            draft: number;
            /** Format: int32 */
            published: number;
            /** Format: int32 */
            archived: number;
        };
        /** @description The subject's code and groups. The class and the edition can never change. */
        "LearningPlatform.Contracts.Academic.UpdateSubjectRequest": {
            code: string;
            groups: string[];
            version: string;
        };
        /** @description A new Draft quiz anchored to an L1 node or a Class. */
        "LearningPlatform.Contracts.Assessment.CreateQuizRequest": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizTranslationInput"][];
            rules: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizRuleInput"][];
        };
        /**
         * @description A new Draft test anchored to an L1 node or a Class: its texts, the duration of an attempt, the availability window
         *     (`OpensAt` before `ClosesAt`), how many attempts a Student may make and the question items in order (MCQ
         *     questions of the class; their published versions are pinned when the test is published).
         */
        "LearningPlatform.Contracts.Assessment.CreateTestRequest": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizTranslationInput"][];
            /** Format: int32 */
            durationMinutes: number;
            /** Format: date-time */
            opensAt: string;
            /** Format: date-time */
            closesAt: string;
            /** Format: int32 */
            maxAttempts: number;
            questionItemIds: string[];
        };
        /** @description Sets or changes the grade of one CQ part: whole marks from 0 to the part's marks and an optional comment. */
        "LearningPlatform.Contracts.Assessment.GradeCqPartRequest": {
            /** Format: int32 */
            marks: number;
            comment?: string | null;
        };
        /** @description One attempt for its assigned grader (no Student identity; MCQ questions are graded automatically and not shown). */
        "LearningPlatform.Contracts.Assessment.GradingAttemptResponse": {
            /** Format: uuid */
            attemptId: string;
            /** Format: uuid */
            testId: string;
            status: string;
            /** Format: date-time */
            finishedAt?: string | null;
            isAssignedToMe: boolean;
            /** Format: date-time */
            resultsReleasedAt?: string | null;
            /** Format: int32 */
            marks: number;
            /** Format: int32 */
            maxMarks: number;
            questions: components["schemas"]["LearningPlatform.Contracts.Assessment.GradingQuestionResponse"][];
        };
        /** @description A finished attempt in a test's grading queue (no Student identity). */
        "LearningPlatform.Contracts.Assessment.GradingAttemptSummaryResponse": {
            /** Format: uuid */
            attemptId: string;
            status: string;
            /** Format: date-time */
            finishedAt?: string | null;
            isAssigned: boolean;
            isAssignedToMe: boolean;
            /** Format: int32 */
            partCount: number;
            /** Format: int32 */
            gradedCount: number;
            /** Format: int32 */
            marks: number;
            /** Format: int32 */
            maxMarks: number;
        };
        /** @description One CQ part of an attempt for its grader: every language's prompt, model answer and marking guide, the Student's answer and the grade. */
        "LearningPlatform.Contracts.Assessment.GradingPartResponse": {
            /** Format: uuid */
            partId: string;
            /** Format: int32 */
            position: number;
            /** Format: int32 */
            maxMarks: number;
            prompts: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
            modelAnswers: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
            markingGuides: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
            answer?: string | null;
            /** Format: int32 */
            marks?: number | null;
            comment?: string | null;
            /** Format: date-time */
            gradedAt?: string | null;
        };
        /** @description A CQ question of an attempt: its stimulus in every language and its parts. */
        "LearningPlatform.Contracts.Assessment.GradingQuestionResponse": {
            /** Format: int32 */
            position: number;
            /** Format: uuid */
            versionId: string;
            stimuli: components["schemas"]["LearningPlatform.Contracts.Assessment.GradingStimulusResponse"][];
            parts: components["schemas"]["LearningPlatform.Contracts.Assessment.GradingPartResponse"][];
        };
        "LearningPlatform.Contracts.Assessment.GradingStimulusResponse": {
            languageCode: string;
            label: string;
            stimulus: string;
        };
        "LearningPlatform.Contracts.Assessment.QuestionReservationResponse": {
            /** Format: uuid */
            itemId: string;
            isReserved: boolean;
        };
        /** @description Publish, unpublish or archive. `Version` is the quiz's. */
        "LearningPlatform.Contracts.Assessment.QuizActionRequest": {
            version: string;
        };
        /** @description One answer: the options selected for the question at `Position` (none for a skipped question). */
        "LearningPlatform.Contracts.Assessment.QuizAnswerInput": {
            /** Format: int32 */
            position: number;
            optionIds: string[];
        };
        /**
         * @description A quiz for administrators. `CreatedBy` is its author (the only one who edits its Draft); `PublishedBy` is
         *     the different administrator who approved the current publication: set only while the quiz is Published.
         */
        "LearningPlatform.Contracts.Assessment.QuizResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            classId: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            status: string;
            isPreview: boolean;
            translations: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizTranslationResponse"][];
            rules: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizRuleResponse"][];
            /** Format: int32 */
            questionCount: number;
            /** Format: uuid */
            createdBy: string;
            /** Format: date-time */
            createdAt: string;
            /** Format: date-time */
            publishedAt?: string | null;
            /** Format: uuid */
            publishedBy?: string | null;
            version: string;
        };
        /** @description One selection rule: `QuestionCount` published questions of a difficulty (any when null) at or below the anchor. */
        "LearningPlatform.Contracts.Assessment.QuizRuleInput": {
            difficulty?: string | null;
            /** Format: int32 */
            questionCount: number;
        };
        /** @description A rule with the number of published questions that match it now (`Available`). */
        "LearningPlatform.Contracts.Assessment.QuizRuleResponse": {
            /** Format: int32 */
            position: number;
            difficulty?: string | null;
            /** Format: int32 */
            questionCount: number;
            /** Format: int32 */
            available: number;
        };
        "LearningPlatform.Contracts.Assessment.QuizTranslationInput": {
            languageCode: string;
            title: string;
            description?: string | null;
        };
        "LearningPlatform.Contracts.Assessment.QuizTranslationResponse": {
            languageCode: string;
            title: string;
            description?: string | null;
        };
        /** @description Saves (replaces) the selection of one question of an InProgress attempt; an empty list clears it. */
        "LearningPlatform.Contracts.Assessment.SaveTestAnswerRequest": {
            optionIds: string[];
        };
        /** @description L6.3: saves (replaces) the typed answer of one CQ part (plain text, at most 5,000 characters); empty or null clears it. */
        "LearningPlatform.Contracts.Assessment.SaveTestCqAnswerRequest": {
            text?: string | null;
        };
        /** @description Reserves a question for tests (never offered in practice quizzes) or releases it. */
        "LearningPlatform.Contracts.Assessment.SetQuestionReservationRequest": {
            reserved: boolean;
        };
        /** @description Sets or clears the free-preview designation (content.preview). `Version` is the quiz's. */
        "LearningPlatform.Contracts.Assessment.SetQuizPreviewRequest": {
            preview: boolean;
            version: string;
        };
        /** @description Sets or clears the free-preview designation (content.preview). `Version` is the test's. */
        "LearningPlatform.Contracts.Assessment.SetTestPreviewRequest": {
            preview: boolean;
            version: string;
        };
        /**
         * @description Starts revision practice of an approved class: up to `QuestionCount` (1–50) of the Student's open mistakes that
         *     can be practised now, picked at random; resumes the Student's unsubmitted revision of the class instead when there is one.
         */
        "LearningPlatform.Contracts.Assessment.StartRevisionRequest": {
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            questionCount: number;
        };
        /**
         * @description One attempt of the Student. `Kind`: `Quiz` or `Test`; `ActivityId`: the quiz or test;
         *     `Title` in `Language` (a fallback when it is not the interface language); `Status`: `InProgress`,
         *     `Submitted` or (a test at its deadline) `Expired`; `AttemptNumber` for a test. `ResultsAvailable`:
         *     a submitted quiz, or a finished test whose results are released; only then `CorrectCount` of
         *     `McqQuestionCount` and, for a test with CQs, `CqMarks` of `CqMaxMarks` (separately).
         */
        "LearningPlatform.Contracts.Assessment.StudentAttemptHistoryItemResponse": {
            kind: string;
            /** Format: uuid */
            attemptId: string;
            /** Format: uuid */
            activityId: string;
            /** Format: uuid */
            classId: string;
            title: string;
            language: string;
            isFallback: boolean;
            status: string;
            /** Format: int32 */
            attemptNumber?: number | null;
            /** Format: int32 */
            questionCount: number;
            /** Format: date-time */
            startedAt: string;
            /** Format: date-time */
            finishedAt?: string | null;
            resultsAvailable: boolean;
            /** Format: int32 */
            correctCount?: number | null;
            /** Format: int32 */
            mcqQuestionCount?: number | null;
            /** Format: int32 */
            cqMarks?: number | null;
            /** Format: int32 */
            cqMaxMarks?: number | null;
        };
        /** @description A visible chapter, its totals and its visible topics in display order. */
        "LearningPlatform.Contracts.Assessment.StudentChapterProgressResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            totals: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentProgressTotals"];
            topics: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTopicProgressResponse"][];
        };
        /**
         * @description The mistakes of one approved class. `Open` and `Resolved`: mistakes by status; `Revisable`: open
         *     mistakes that can be practised now (see LearningPlatform.Contracts.Assessment.StudentMistakeResponse.Revision);
         *     `InProgressRevisionAttemptId`: the Student's unsubmitted revision of the class, if any.
         */
        "LearningPlatform.Contracts.Assessment.StudentClassMistakeSummaryResponse": {
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            grade: number;
            /** Format: int32 */
            open: number;
            /** Format: int32 */
            resolved: number;
            /** Format: int32 */
            revisable: number;
            /** Format: uuid */
            inProgressRevisionAttemptId?: string | null;
        };
        /**
         * @description `GET /me/progress/classes/{classId}`: an approved class, its totals (quizzes and tests anchored to the class
         *                 itself included) and its visible subjects in display order.
         */
        "LearningPlatform.Contracts.Assessment.StudentClassProgressResponse": {
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            grade: number;
            totals: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentProgressTotals"];
            subjects: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentSubjectProgressResponse"][];
        };
        /** @description One approved class on the dashboard: its grade and its totals. */
        "LearningPlatform.Contracts.Assessment.StudentClassProgressSummaryResponse": {
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            grade: number;
            totals: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentProgressTotals"];
        };
        /**
         * @description One mistake: a question version the Student answered wrongly. The stem is the Student's own question (shown like a
         *     submitted attempt; never the options, the key or the explanation here). `Revision` (open mistakes only, else
         *     `null`): `Available` (can be practised now), `Locked` (needs a subscription; not from a free preview),
         *     `Updated` (the question has a newer version; the mistake stays as it was) or `Unavailable` (withdrawn,
         *     hidden or reserved for tests). `LastWrongKind` (`Quiz`, `Test` or `Revision`) and
         *     `LastWrongAttemptId` name the attempt of the latest wrong answer.
         */
        "LearningPlatform.Contracts.Assessment.StudentMistakeResponse": {
            /** Format: uuid */
            versionId: string;
            /** Format: uuid */
            itemId: string;
            /** Format: uuid */
            classId: string;
            status: string;
            /** Format: int32 */
            wrongCount: number;
            /** Format: date-time */
            firstWrongAt: string;
            /** Format: date-time */
            lastWrongAt: string;
            /** Format: date-time */
            resolvedAt?: string | null;
            stem: string;
            language: string;
            isFallback: boolean;
            revision?: string | null;
            lastWrongKind: string;
            /** Format: uuid */
            lastWrongAttemptId: string;
        };
        /** @description `GET /me/mistakes/summary`: every approved class in grade order (none: an empty list). */
        "LearningPlatform.Contracts.Assessment.StudentMistakeSummaryResponse": {
            classes: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentClassMistakeSummaryResponse"][];
        };
        /**
         * @description Practice-quiz progress of one scope. `Available`: the published quizzes the Student can see now; `Attempted`:
         *     those with at least one submitted attempt; `CorrectCount` of `QuestionCount`: summed over the latest submitted
         *     attempt of each attempted quiz (D2).
         */
        "LearningPlatform.Contracts.Assessment.StudentPracticeProgress": {
            /** Format: int32 */
            available: number;
            /** Format: int32 */
            attempted: number;
            /** Format: int32 */
            correctCount: number;
            /** Format: int32 */
            questionCount: number;
        };
        /** @description `GET /me/progress`: every approved class of the Student in grade order (none: an empty list). */
        "LearningPlatform.Contracts.Assessment.StudentProgressSummaryResponse": {
            classes: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentClassProgressSummaryResponse"][];
        };
        /** @description Practice and test progress of one scope, kept apart. */
        "LearningPlatform.Contracts.Assessment.StudentProgressTotals": {
            practice: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentPracticeProgress"];
            tests: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestProgress"];
        };
        "LearningPlatform.Contracts.Assessment.StudentQuizAttemptResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            quizId: string;
            quizTitle: string;
            status: string;
            /** Format: date-time */
            startedAt: string;
            /** Format: date-time */
            submittedAt?: string | null;
            /** Format: int32 */
            questionCount: number;
            /** Format: int32 */
            correctCount?: number | null;
            questions: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizQuestionResponse"][];
        };
        "LearningPlatform.Contracts.Assessment.StudentQuizOptionResponse": {
            /** Format: uuid */
            id: string;
            text: string;
        };
        /**
         * @description One question of an attempt in its shown language, options in this attempt's order. `SelectMultiple` says whether
         *     more than one option is correct (so the Student may select several), never which. The selected options, the grade,
         *     the correct options and the explanation are filled only once the attempt is submitted.
         */
        "LearningPlatform.Contracts.Assessment.StudentQuizQuestionResponse": {
            /** Format: int32 */
            position: number;
            stem: string;
            language: string;
            isFallback: boolean;
            selectMultiple: boolean;
            options: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizOptionResponse"][];
            selectedOptionIds?: string[] | null;
            isCorrect?: boolean | null;
            correctOptionIds?: string[] | null;
            explanation?: string | null;
        };
        "LearningPlatform.Contracts.Assessment.StudentQuizResponse": {
            /** Format: uuid */
            id: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            /** Format: uuid */
            classId: string;
            access: string;
            title: string;
            description?: string | null;
            language: string;
            isFallback: boolean;
            /** Format: int32 */
            questionCount: number;
            /** Format: uuid */
            inProgressAttemptId?: string | null;
            /** @description The Student's latest submitted result of a quiz. */
            lastResult?: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizResultSummary"] | null;
        };
        /** @description The Student's latest submitted result of a quiz. */
        "LearningPlatform.Contracts.Assessment.StudentQuizResultSummary": {
            /** Format: uuid */
            attemptId: string;
            /** Format: int32 */
            correctCount: number;
            /** Format: int32 */
            questionCount: number;
            /** Format: date-time */
            submittedAt: string;
        };
        /**
         * @description A revision attempt, like a practice quiz attempt: questions and options before submission; the answers, grades, key and
         *     explanations after (submitted with LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest).
         */
        "LearningPlatform.Contracts.Assessment.StudentRevisionAttemptResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            classId: string;
            /** Format: int32 */
            grade: number;
            status: string;
            /** Format: date-time */
            startedAt: string;
            /** Format: date-time */
            submittedAt?: string | null;
            /** Format: int32 */
            questionCount: number;
            /** Format: int32 */
            correctCount?: number | null;
            questions: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizQuestionResponse"][];
        };
        /** @description A visible subject, its totals and its visible chapters in display order. */
        "LearningPlatform.Contracts.Assessment.StudentSubjectProgressResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            totals: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentProgressTotals"];
            chapters: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentChapterProgressResponse"][];
        };
        /**
         * @description One of the Student's attempts. InProgress: the questions and saved selections, never the key. Finished before the
         *     window closes: no questions and no score (`ResultsReleased` false, released at `ResultsAvailableAt`). After:
         *     the score, grades, key and explanations.
         */
        "LearningPlatform.Contracts.Assessment.StudentTestAttemptResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            testId: string;
            testTitle: string;
            status: string;
            /** Format: int32 */
            attemptNumber: number;
            /** Format: date-time */
            startedAt: string;
            /** Format: date-time */
            deadlineAt: string;
            /** Format: date-time */
            finishedAt?: string | null;
            /** Format: date-time */
            serverNow: string;
            /** Format: int32 */
            questionCount: number;
            /** Format: date-time */
            resultsAvailableAt: string;
            resultsReleased: boolean;
            /** Format: int32 */
            correctCount?: number | null;
            questions: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestQuestionResponse"][];
            hasCqQuestions: boolean;
            /** Format: int32 */
            mcqQuestionCount: number;
            /** Format: int32 */
            cqMarks?: number | null;
            /** Format: int32 */
            cqMaxMarks?: number | null;
        };
        /**
         * @description L6.3: one CQ part of an attempt question. The prompt and marks always; the Student's answer always; the marks
         *     awarded, the grader's comment and the model answer only once the results are released. A marking guide is never given.
         */
        "LearningPlatform.Contracts.Assessment.StudentTestCqPartResponse": {
            /** Format: uuid */
            partId: string;
            /** Format: int32 */
            position: number;
            /** Format: int32 */
            maxMarks: number;
            prompt: string;
            language: string;
            isFallback: boolean;
            answer?: string | null;
            /** Format: int32 */
            marks?: number | null;
            comment?: string | null;
            modelAnswer?: string | null;
        };
        /**
         * @description Test progress of one scope. `Available`: the published tests the Student can see whose window has opened;
         *     `Attempted`: those with at least one finished attempt; `AwaitingResults`: attempted, results not released yet.
         *     Over the latest finished attempt of each test whose results are released (D2): `McqCorrectCount` of
         *     `McqQuestionCount` and, separately (D3), `CqMarks` of `CqMaxMarks`.
         */
        "LearningPlatform.Contracts.Assessment.StudentTestProgress": {
            /** Format: int32 */
            available: number;
            /** Format: int32 */
            attempted: number;
            /** Format: int32 */
            awaitingResults: number;
            /** Format: int32 */
            mcqCorrectCount: number;
            /** Format: int32 */
            mcqQuestionCount: number;
            /** Format: int32 */
            cqMarks: number;
            /** Format: int32 */
            cqMaxMarks: number;
        };
        /**
         * @description One question of an attempt in its shown language, options in this attempt's order. While InProgress the saved
         *     selection is shown; the grade, the correct options and the explanation only once the results are released.
         */
        "LearningPlatform.Contracts.Assessment.StudentTestQuestionResponse": {
            /** Format: int32 */
            position: number;
            stem: string;
            language: string;
            isFallback: boolean;
            selectMultiple: boolean;
            options: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizOptionResponse"][];
            selectedOptionIds: string[];
            isCorrect?: boolean | null;
            correctOptionIds?: string[] | null;
            explanation?: string | null;
            contentType: string;
            cqParts?: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestCqPartResponse"][] | null;
        };
        /**
         * @description A test for a Student. `State` is Upcoming before `OpensAt`, Open until `ClosesAt`, then Closed;
         *     `ResultsReleased` is true from `ClosesAt` on. `ServerNow` is the server's clock (timers are display only).
         */
        "LearningPlatform.Contracts.Assessment.StudentTestResponse": {
            /** Format: uuid */
            id: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            /** Format: uuid */
            classId: string;
            access: string;
            title: string;
            description?: string | null;
            language: string;
            isFallback: boolean;
            /** Format: int32 */
            questionCount: number;
            /** Format: int32 */
            durationMinutes: number;
            /** Format: date-time */
            opensAt: string;
            /** Format: date-time */
            closesAt: string;
            /** Format: int32 */
            maxAttempts: number;
            /** Format: int32 */
            attemptsUsed: number;
            state: string;
            resultsReleased: boolean;
            /** Format: uuid */
            inProgressAttemptId?: string | null;
            /**
             * @description The Student's latest finished attempt of a test; given only once the results are released (MCQ-only tests: the window
             *     closed; tests with CQs: the explicit release). MCQ results and CQ marks are reported separately (L6-D19):
             *     `CorrectCount` of `McqQuestionCount`, and `CqMarks` of `CqMaxMarks` (null without CQs).
             */
            lastResult?: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestResultSummary"] | null;
            /** Format: date-time */
            serverNow: string;
            hasCqQuestions: boolean;
        };
        /**
         * @description The Student's latest finished attempt of a test; given only once the results are released (MCQ-only tests: the window
         *     closed; tests with CQs: the explicit release). MCQ results and CQ marks are reported separately (L6-D19):
         *     `CorrectCount` of `McqQuestionCount`, and `CqMarks` of `CqMaxMarks` (null without CQs).
         */
        "LearningPlatform.Contracts.Assessment.StudentTestResultSummary": {
            /** Format: uuid */
            attemptId: string;
            /** Format: int32 */
            correctCount: number;
            /** Format: int32 */
            questionCount: number;
            /** Format: date-time */
            finishedAt: string;
            /** Format: int32 */
            mcqQuestionCount: number;
            /** Format: int32 */
            cqMarks?: number | null;
            /** Format: int32 */
            cqMaxMarks?: number | null;
        };
        /** @description A visible topic and its totals (its subtopics' quizzes and tests included). */
        "LearningPlatform.Contracts.Assessment.StudentTopicProgressResponse": {
            /** Format: uuid */
            id: string;
            text: components["schemas"]["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
            totals: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentProgressTotals"];
        };
        /** @description Submits every answer at once; the attempt is graded and final. */
        "LearningPlatform.Contracts.Assessment.SubmitQuizAttemptRequest": {
            answers: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizAnswerInput"][];
        };
        /** @description Publish, unpublish or archive. `Version` is the test's. */
        "LearningPlatform.Contracts.Assessment.TestActionRequest": {
            version: string;
        };
        /**
         * @description The grading state of a test: its attempts' progress and whether its results can be released (a test with CQs, the
         *     window closed, every CQ answer graded, not yet released).
         */
        "LearningPlatform.Contracts.Assessment.TestGradingResponse": {
            /** Format: uuid */
            testId: string;
            hasCqQuestions: boolean;
            /** Format: date-time */
            closesAt: string;
            /** Format: date-time */
            resultsReleasedAt?: string | null;
            /** Format: int32 */
            attemptCount: number;
            /** Format: int32 */
            ungradedPartCount: number;
            canRelease: boolean;
            attempts: components["schemas"]["LearningPlatform.Contracts.Assessment.GradingAttemptSummaryResponse"][];
        };
        /**
         * @description A published question a test may use: an MCQ (with whether it is reserved for tests) or, L6.3, a CQ (never reserved:
         *     CQs are never offered in practice quizzes).
         */
        "LearningPlatform.Contracts.Assessment.TestQuestionCandidateResponse": {
            /** Format: uuid */
            itemId: string;
            /** Format: uuid */
            versionId: string;
            title?: string | null;
            difficulty: string;
            isReserved: boolean;
            contentType: string;
        };
        /**
         * @description A question of a test. `VersionId` is the pinned version once the test is published; `PublishedVersionId` is
         *     the item's current published version (`null` when it has none, so the test cannot be published).
         */
        "LearningPlatform.Contracts.Assessment.TestQuestionResponse": {
            /** Format: int32 */
            position: number;
            /** Format: uuid */
            itemId: string;
            /** Format: uuid */
            versionId?: string | null;
            /** Format: uuid */
            publishedVersionId?: string | null;
            title?: string | null;
            difficulty?: string | null;
            isReserved: boolean;
            contentType: string;
        };
        /**
         * @description A test for administrators. `CreatedBy` is its author (the only one who edits its Draft); `PublishedBy` is
         *     the different administrator who approved the current publication. `AttemptCount` counts every Student attempt.
         */
        "LearningPlatform.Contracts.Assessment.TestResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            classId: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            status: string;
            isPreview: boolean;
            translations: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizTranslationResponse"][];
            /** Format: int32 */
            durationMinutes: number;
            /** Format: date-time */
            opensAt: string;
            /** Format: date-time */
            closesAt: string;
            /** Format: int32 */
            maxAttempts: number;
            questions: components["schemas"]["LearningPlatform.Contracts.Assessment.TestQuestionResponse"][];
            /** Format: int32 */
            questionCount: number;
            /** Format: int32 */
            attemptCount: number;
            /** Format: uuid */
            createdBy: string;
            /** Format: date-time */
            createdAt: string;
            /** Format: date-time */
            publishedAt?: string | null;
            /** Format: uuid */
            publishedBy?: string | null;
            version: string;
            hasCqQuestions: boolean;
            /** Format: date-time */
            resultsReleasedAt?: string | null;
        };
        /** @description Replaces the texts and rules of a Draft quiz. `Version` is the quiz's. */
        "LearningPlatform.Contracts.Assessment.UpdateQuizRequest": {
            version: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizTranslationInput"][];
            rules: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizRuleInput"][];
        };
        /** @description Replaces everything editable of a Draft test. `Version` is the test's. */
        "LearningPlatform.Contracts.Assessment.UpdateTestRequest": {
            version: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizTranslationInput"][];
            /** Format: int32 */
            durationMinutes: number;
            /** Format: date-time */
            opensAt: string;
            /** Format: date-time */
            closesAt: string;
            /** Format: int32 */
            maxAttempts: number;
            questionItemIds: string[];
        };
        /**
         * @description One audit event with every recorded field (`GET /api/v1/audit-logs/{id}`, SuperAdmin only).
         *     LearningPlatform.Contracts.Audit.AuditLogDetailResponse.Changes and LearningPlatform.Contracts.Audit.AuditLogDetailResponse.Metadata are as stored (redacted when written), with email addresses
         *     additionally masked (`a***@example.com`).
         */
        "LearningPlatform.Contracts.Audit.AuditLogDetailResponse": {
            /**
             * Format: uuid
             * @description The event id.
             */
            id: string;
            /**
             * Format: date-time
             * @description When it happened (UTC).
             */
            occurredAt: string;
            /** @description Stable action code. */
            action: string;
            /** @description `Success` or `Failure`. */
            outcome: string;
            /**
             * Format: uuid
             * @description The acting user's id, if any.
             */
            actorUserId?: string | null;
            /** @description The acting user's role at the time, if any. */
            actorRole?: string | null;
            /** @description The affected entity's type, if any. */
            entityType?: string | null;
            /** @description The affected entity's id, if any. */
            entityId?: string | null;
            /** @description The client IP address of the request, if recorded. */
            ipAddress?: string | null;
            /** @description The client user agent of the request, if recorded. */
            userAgent?: string | null;
            /** @description The request's correlation id, matching the API logs. */
            correlationId?: string | null;
            /** @description Changed values (JSON), if any. */
            changes?: unknown;
            /** @description Extra context (JSON), if any. */
            metadata?: unknown;
        };
        /** @description A page of audit events (the approved cursor-pagination exception: no page number or total count). */
        "LearningPlatform.Contracts.Audit.AuditLogPageResponse": {
            /** @description At most PageSize events, newest first. */
            items: components["schemas"]["LearningPlatform.Contracts.Audit.AuditLogSummaryResponse"][];
            /** @description The cursor for the next page, or `null` on the last page. */
            nextCursor?: string | null;
            /**
             * Format: int32
             * @description The page size used.
             */
            pageSize: number;
        };
        /**
         * @description One audit event in the list: summary fields only. Never contains the IP address, user agent, correlation id,
         *     changes or metadata (those are in LearningPlatform.Contracts.Audit.AuditLogDetailResponse).
         */
        "LearningPlatform.Contracts.Audit.AuditLogSummaryResponse": {
            /**
             * Format: uuid
             * @description The event id.
             */
            id: string;
            /**
             * Format: date-time
             * @description When it happened (UTC).
             */
            occurredAt: string;
            /** @description Stable action code; the interface translates it. */
            action: string;
            /** @description `Success` or `Failure`. */
            outcome: string;
            /**
             * Format: uuid
             * @description The acting user's id, if any (system actions have none).
             */
            actorUserId?: string | null;
            /** @description The acting user's role at the time, if any. */
            actorRole?: string | null;
            /** @description The affected entity's type, if any. */
            entityType?: string | null;
            /** @description The affected entity's id, if any. */
            entityId?: string | null;
        };
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.ClassSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.ClassSummaryResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.CurriculumEditionResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.CurriculumEditionResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentChapterResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.StudentChapterResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentClassResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.StudentClassResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentSubjectResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.StudentSubjectResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Academic.StudentTopicResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Academic.StudentTopicResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.QuizResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Assessment.QuizResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentAttemptHistoryItemResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentAttemptHistoryItemResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentMistakeResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentMistakeResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentQuizResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentQuizResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.StudentTestResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Assessment.StudentTestResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Assessment.TestResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Assessment.TestResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Content.ContentAssetResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Content.ContentAssetResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Content.ContentItemSummaryResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Content.ContentItemSummaryResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.Content.StudentContentItemResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.Content.StudentContentItemResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.StudentTools.StudentBookmarkResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.StudentTools.StudentBookmarkResponse"][];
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
        /** @description Standard envelope for paginated list responses. */
        "LearningPlatform.Contracts.Common.PagedResponse`1[[LearningPlatform.Contracts.StudentTools.StudentNoteResponse, LearningPlatform.Contracts, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null]]": {
            /** @description Items on the current page. */
            items: components["schemas"]["LearningPlatform.Contracts.StudentTools.StudentNoteResponse"][];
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
        /** @description Archive the item (nothing Draft, Submitted or Published remains). `Version` is the item's. */
        "LearningPlatform.Contracts.Content.ArchiveContentItemRequest": {
            version: string;
        };
        /** @description A file attached to a content version. `Sha256` is the lowercase hex digest of the stored bytes. */
        "LearningPlatform.Contracts.Content.ContentAssetResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            versionId: string;
            kind: string;
            fileName: string;
            /** Format: int64 */
            sizeBytes: number;
            sha256: string;
            /** Format: uuid */
            createdBy: string;
            /** Format: date-time */
            createdAt: string;
        };
        "LearningPlatform.Contracts.Content.ContentDecisionResponse": {
            /** Format: uuid */
            id: string;
            kind: string;
            /** Format: uuid */
            actorId: string;
            text?: string | null;
            /** Format: date-time */
            createdAt: string;
        };
        /** @description One item with the versions and decisions the caller may see (read-access rules, C0 §6). */
        "LearningPlatform.Contracts.Content.ContentItemDetailResponse": {
            item: components["schemas"]["LearningPlatform.Contracts.Content.ContentItemSummaryResponse"];
            versions: components["schemas"]["LearningPlatform.Contracts.Content.ContentVersionResponse"][];
        };
        /**
         * @description An item in a list: its anchor, status and the title shown for it (its published or latest visible version).
         *     L2.1: `Kind` is that version's lesson kind (`null` for a question); `SortOrder` its position among the
         *     anchor's items.
         */
        "LearningPlatform.Contracts.Content.ContentItemSummaryResponse": {
            /** Format: uuid */
            id: string;
            contentType: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            /** Format: uuid */
            classId: string;
            status: string;
            /** Format: uuid */
            publishedVersionId?: string | null;
            isPreview: boolean;
            title?: string | null;
            titleLanguage?: string | null;
            /** Format: date-time */
            createdAt: string;
            version: string;
            kind?: string | null;
            /** Format: int32 */
            sortOrder: number;
        };
        /**
         * @description L2.1: the lessons (Active TextNote items) of one anchor that the caller may see, first to last, and the order token
         *     a reorder must send back.
         */
        "LearningPlatform.Contracts.Content.ContentLessonOrderResponse": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            items: components["schemas"]["LearningPlatform.Contracts.Content.ContentItemSummaryResponse"][];
            version: string;
        };
        /** @description A lifecycle action on one version (submit, retract, approve and publish, archive). `Version` is the version's. */
        "LearningPlatform.Contracts.Content.ContentVersionActionRequest": {
            version: string;
        };
        /**
         * @description A version with its languages, review history and file metadata (OB-61; never bytes, paths or storage keys).
         *     `Translations` (title and body) is filled for the item's open (Draft or Submitted) and Published versions in an
         *     item response, and always by `GET …/versions/{versionId}`; otherwise it is `null` (load it on demand).
         *     `Languages` is always filled.
         */
        "LearningPlatform.Contracts.Content.ContentVersionResponse": {
            /** Format: uuid */
            id: string;
            /** Format: int32 */
            number: number;
            state: string;
            /** Format: uuid */
            authorId: string;
            /** Format: uuid */
            sourceVersionId?: string | null;
            requiredLanguageCode?: string | null;
            /** Format: date-time */
            createdAt: string;
            /** Format: date-time */
            submittedAt?: string | null;
            /** Format: date-time */
            retractedAt?: string | null;
            /** Format: date-time */
            publishedAt?: string | null;
            /** Format: date-time */
            supersededAt?: string | null;
            /** Format: date-time */
            withdrawnAt?: string | null;
            /** Format: uuid */
            withdrawnBy?: string | null;
            withdrawalCategory?: string | null;
            withdrawalReason?: string | null;
            /** Format: date-time */
            archivedAt?: string | null;
            languages: string[];
            translations?: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationResponse"][] | null;
            decisions: components["schemas"]["LearningPlatform.Contracts.Content.ContentDecisionResponse"][];
            version: string;
            assets: components["schemas"]["LearningPlatform.Contracts.Content.ContentAssetResponse"][];
            /** @description The question part of a version (admin only: it carries the answer key). */
            question?: components["schemas"]["LearningPlatform.Contracts.Content.McqQuestionResponse"] | null;
            /** @description The CQ part of a version (admin only: it carries the model answers and marking guides). */
            cqQuestion?: components["schemas"]["LearningPlatform.Contracts.Content.CqQuestionResponse"] | null;
            kind?: string | null;
            /**
             * @description L3.1: the video of a version, for staff only: its processing status (`Reserved`, `AwaitingUpload`,
             *     `Processing`, `Ready`, `Failed`), why it failed, the limits it was reserved with, and the size and
             *     duration once known. Never the provider's id or any address.
             */
            video?: components["schemas"]["LearningPlatform.Contracts.Content.ContentVideoResponse"] | null;
        };
        /**
         * @description L3.1: a short-lived staff preview address of a ready video. `Provider` is `Fake` in development and tests
         *     (nothing to embed); `CloudflareStream` is a signed, short-lived player address the admin interface opens in a
         *     new tab. The address is a credential: never stored or logged. Never for Students.
         */
        "LearningPlatform.Contracts.Content.ContentVideoPreviewResponse": {
            provider: string;
            url: string;
            /** Format: date-time */
            expiresAt: string;
        };
        /**
         * @description L3.1: the video of a version, for staff only: its processing status (`Reserved`, `AwaitingUpload`,
         *     `Processing`, `Ready`, `Failed`), why it failed, the limits it was reserved with, and the size and
         *     duration once known. Never the provider's id or any address.
         */
        "LearningPlatform.Contracts.Content.ContentVideoResponse": {
            /** Format: uuid */
            id: string;
            status: string;
            failureCode?: string | null;
            /** Format: int64 */
            maxBytes: number;
            /** Format: int32 */
            maxDurationSeconds: number;
            /** Format: int64 */
            sizeBytes?: number | null;
            /** Format: int32 */
            durationSeconds?: number | null;
            /** Format: date-time */
            uploadExpiresAt?: string | null;
            /** Format: date-time */
            statusChangedAt: string;
            /** Format: date-time */
            readyAt?: string | null;
        };
        /**
         * @description L3.1, L3.2a: a one-time resumable upload address for the Draft's new video, already created for the requested size
         *     (tus 1.0.0: `HEAD` for the offset, then `PATCH` with `application/offset+octet-stream`), valid until
         *     `UploadExpiresAt`. The address is a credential: it is shown once and never stored. A relative address belongs to
         *     this API (the development fake provider) and needs the session and the anti-forgery token; an absolute `https`
         *     address is the video provider's and must be sent no cookie and no anti-forgery token.
         */
        "LearningPlatform.Contracts.Content.ContentVideoUploadResponse": {
            video: components["schemas"]["LearningPlatform.Contracts.Content.ContentVideoResponse"];
            uploadUrl: string;
            /** Format: date-time */
            uploadExpiresAt: string;
        };
        /** @description One sub-question in display position (the list order). */
        "LearningPlatform.Contracts.Content.CqPartInput": {
            /** Format: int32 */
            marks: number;
            prompts: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextInput"][];
            modelAnswers: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextInput"][];
            markingGuides: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextInput"][];
        };
        "LearningPlatform.Contracts.Content.CqPartResponse": {
            /** Format: uuid */
            id: string;
            /** Format: int32 */
            position: number;
            /** Format: int32 */
            marks: number;
            prompts: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
            modelAnswers: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
            markingGuides: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
        };
        /** @description The CQ part of a version (admin only: it carries the model answers and marking guides). */
        "LearningPlatform.Contracts.Content.CqQuestionResponse": {
            difficulty: string;
            tags: string[];
            /** Format: int32 */
            totalMarks: number;
            parts: components["schemas"]["LearningPlatform.Contracts.Content.CqPartResponse"][];
        };
        /** @description A new Draft version copied from an existing version of the same item. `Version` is the item's. */
        "LearningPlatform.Contracts.Content.CreateContentVersionRequest": {
            /** Format: uuid */
            sourceVersionId: string;
            version: string;
        };
        /** @description A new CqQuestion item with its first Draft version, anchored to an L1 node or a Class. */
        "LearningPlatform.Contracts.Content.CreateCqQuestionRequest": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
            difficulty: string;
            tags: string[];
            parts: components["schemas"]["LearningPlatform.Contracts.Content.CqPartInput"][];
        };
        /** @description A new McqQuestion item with its first Draft version, anchored to an L1 node or a Class. */
        "LearningPlatform.Contracts.Content.CreateMcqQuestionRequest": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
            difficulty: string;
            tags: string[];
            options: components["schemas"]["LearningPlatform.Contracts.Content.McqOptionInput"][];
            explanations: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextInput"][];
        };
        /**
         * @description A new TextNote item with its first Draft version (version 1), anchored to an L1 node. `Kind` (L2.1): the
         *     lesson kind; `Note` when omitted.
         */
        "LearningPlatform.Contracts.Content.CreateTextNoteRequest": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
            kind?: string | null;
        };
        /**
         * @description L3.1: a Video item with its first Draft version, on a Topic or Subtopic only (owner decision D2). Each translation
         *     carries the title and a description (`Body`). The video itself is uploaded to the Draft afterwards.
         */
        "LearningPlatform.Contracts.Content.CreateVideoRequest": {
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
        };
        /** @description One answer option in display position (the list order), with its texts; `IsCorrect` marks the key. */
        "LearningPlatform.Contracts.Content.McqOptionInput": {
            isCorrect: boolean;
            texts: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextInput"][];
        };
        "LearningPlatform.Contracts.Content.McqOptionResponse": {
            /** Format: uuid */
            id: string;
            /** Format: int32 */
            position: number;
            isCorrect: boolean;
            texts: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
        };
        /** @description The question part of a version (admin only: it carries the answer key). */
        "LearningPlatform.Contracts.Content.McqQuestionResponse": {
            difficulty: string;
            tags: string[];
            options: components["schemas"]["LearningPlatform.Contracts.Content.McqOptionResponse"][];
            explanations: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextResponse"][];
        };
        /**
         * @description OB-41: another question of the same class whose stem is exactly the same text (normalized: case, spacing, Unicode
         *     form) in one language. A warning only; nothing is merged.
         */
        "LearningPlatform.Contracts.Content.QuestionDuplicateResponse": {
            /** Format: uuid */
            itemId: string;
            title?: string | null;
            languageCode: string;
        };
        /** @description One text of an option or an explanation in one content language. */
        "LearningPlatform.Contracts.Content.QuestionTextInput": {
            languageCode: string;
            text: string;
        };
        "LearningPlatform.Contracts.Content.QuestionTextResponse": {
            languageCode: string;
            text: string;
        };
        /**
         * @description L2.1: the new order of an anchor's lessons: every lesson the caller sees in `GET …/lessons`, each exactly once,
         *     first to last. `Version` is the order token of that list.
         */
        "LearningPlatform.Contracts.Content.ReorderContentLessonsRequest": {
            itemIds: string[];
            version: string;
        };
        /** @description Request a revision of a Submitted version, with the reviewer's comment. */
        "LearningPlatform.Contracts.Content.RequestContentRevisionRequest": {
            version: string;
            comment: string;
        };
        /**
         * @description L3.2a: asks for an upload address for a new video of the caller's own Draft. `Version` is the Draft's token;
         *     `SizeBytes` is the exact size of the file to upload (the resumable upload is created for that length), at
         *     most the platform's limit.
         */
        "LearningPlatform.Contracts.Content.ReserveVideoUploadRequest": {
            version: string;
            /** Format: int64 */
            sizeBytes: number;
        };
        /** @description Restore an earlier approved (Superseded) version while nothing is published, with a reason. */
        "LearningPlatform.Contracts.Content.RestoreContentRequest": {
            version: string;
            reason: string;
        };
        /** @description Replaces the whole CQ of the caller's Draft (labels and stems, difficulty, tags, parts). `Version` is the version's. */
        "LearningPlatform.Contracts.Content.SaveCqQuestionDraftRequest": {
            version: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
            difficulty: string;
            tags: string[];
            parts: components["schemas"]["LearningPlatform.Contracts.Content.CqPartInput"][];
        };
        /** @description Replaces the whole question of the caller's Draft (labels and stems, difficulty, tags, options, explanations). `Version` is the version's. */
        "LearningPlatform.Contracts.Content.SaveMcqQuestionDraftRequest": {
            version: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
            difficulty: string;
            tags: string[];
            options: components["schemas"]["LearningPlatform.Contracts.Content.McqOptionInput"][];
            explanations: components["schemas"]["LearningPlatform.Contracts.Content.QuestionTextInput"][];
        };
        /**
         * @description Replaces the translations of a Draft (every language not listed is removed). `Version` is the version's.
         *     `Kind` (L2.1): the Draft's new lesson kind; unchanged when omitted.
         */
        "LearningPlatform.Contracts.Content.SaveTextNoteDraftRequest": {
            version: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
            kind?: string | null;
        };
        /** @description L3.1: replaces the title and description translations of a video Draft. `Version` is the version's. */
        "LearningPlatform.Contracts.Content.SaveVideoDraftRequest": {
            version: string;
            translations: components["schemas"]["LearningPlatform.Contracts.Content.TextNoteTranslationInput"][];
        };
        /**
         * @description C.2: sets (`true`) or clears (`false`) the item's free-preview designation. `Version` is the item's.
         *     Setting it needs a Published version on a publishable anchor.
         */
        "LearningPlatform.Contracts.Content.SetContentPreviewRequest": {
            preview: boolean;
            version: string;
        };
        /** @description L2.1: one file of a lesson's published version (metadata only; the bytes come from the file's own URL). */
        "LearningPlatform.Contracts.Content.StudentContentFileResponse": {
            /** Format: uuid */
            id: string;
            type: string;
            fileName: string;
            /** Format: int64 */
            sizeBytes: number;
        };
        /**
         * @description The published text of a readable item (a preview or covered by a subscription) in the language shown. `Files`
         *     (L2.1): the published version's files with `Subscribed` access; always empty for a `Preview` (OB-7).
         */
        "LearningPlatform.Contracts.Content.StudentContentItemDetailResponse": {
            /** Format: uuid */
            id: string;
            contentType: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            /** Format: uuid */
            classId: string;
            access: string;
            title: string;
            body: string;
            language: string;
            isFallback: boolean;
            /** Format: date-time */
            publishedAt?: string | null;
            kind: string;
            files: components["schemas"]["LearningPlatform.Contracts.Content.StudentContentFileResponse"][];
        };
        /**
         * @description One published item in a Student list. `Access`: `Preview` (a free preview, readable), `Subscribed`
         *     (covered by an active subscription, readable) or `Locked` (a subscription is required; only the title and the
         *     kind are sent).
         */
        "LearningPlatform.Contracts.Content.StudentContentItemResponse": {
            /** Format: uuid */
            id: string;
            contentType: string;
            anchorKind: string;
            /** Format: uuid */
            anchorId: string;
            access: string;
            text: components["schemas"]["LearningPlatform.Contracts.Content.StudentContentTitleResponse"];
            kind: string;
        };
        /**
         * @description The title of a published item (or its text) in the language shown: the interface language, else the platform
         *     default, else the first available. `IsFallback` is true when it is not the interface language.
         */
        "LearningPlatform.Contracts.Content.StudentContentTitleResponse": {
            title: string;
            language: string;
            isFallback: boolean;
        };
        /**
         * @description L3.2b-1: a short-lived address to watch a video lesson, for a Student with `Subscribed` access. `Provider`
         *     names the video provider (`Fake` in development and tests, whose address plays nothing); the address is a
         *     credential, opened by the browser in a new tab and never stored, logged or audited. `ExpiresAt` is when it stops
         *     working (UTC).
         */
        "LearningPlatform.Contracts.Content.StudentVideoPlaybackResponse": {
            provider: string;
            url: string;
            /** Format: date-time */
            expiresAt: string;
        };
        /** @description One TextNote translation: a title and a Markdown body in one enabled content language. */
        "LearningPlatform.Contracts.Content.TextNoteTranslationInput": {
            languageCode: string;
            title: string;
            body: string;
        };
        "LearningPlatform.Contracts.Content.TextNoteTranslationResponse": {
            languageCode: string;
            title: string;
            body: string;
        };
        /** @description Withdraw the Published version, with a category and a non-empty reason. */
        "LearningPlatform.Contracts.Content.WithdrawContentRequest": {
            version: string;
            category: string;
            reason: string;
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
            /** @description A Student's declared, approved and primary class (S4.3); `null` for every other role. */
            studentClassAccess?: components["schemas"]["LearningPlatform.Contracts.Identity.MeStudentClassAccessResponse"] | null;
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
        /** @description A Student's classes in `/me` (S4-D13R, owner decision D-C). Only for Students; every other role gets `null`. */
        "LearningPlatform.Contracts.Identity.MeStudentClassAccessResponse": {
            /**
             * Format: uuid
             * @description The class the Student declared, or `null`. Descriptive only: it never grants access.
             */
            declaredClassId?: string | null;
            /**
             * @description The classes the Student can use now, in grade order: its approved class access, and only while the account is
             *     active, not deleted and has a confirmed email (the same rule as the class scope); otherwise empty.
             */
            approvedClassIds: string[];
            /**
             * Format: uuid
             * @description The primary class, when it is one of ApprovedClassIds; otherwise `null`.
             */
            primaryClassId?: string | null;
        };
        /**
         * @description One entry of the permission catalog (S2.1c, `GET /permissions`). The interface shows translated labels,
         *     keyed by LearningPlatform.Contracts.Identity.PermissionResponse.Code.
         */
        "LearningPlatform.Contracts.Identity.PermissionResponse": {
            /**
             * Format: uuid
             * @description The fixed permission id.
             */
            id: string;
            /** @description Stable identifier, e.g. `users.read`. */
            code: string;
            /** @description Stable group identifier, e.g. `users`. */
            group: string;
            /** @description Whether SuperAdmin may grant it to any role. */
            isDelegable: boolean;
            /**
             * @description The stable names of the roles SuperAdmin may grant it to (per-role delegation policy,
             *                 OB-59), in fixed role order: for example `["AcademicAdmin"]`; empty for a SuperAdmin-only permission.
             */
            delegableTo: string[];
        };
        /**
         * @description The 10 one-time recovery codes, shown only in this answer (after enabling 2FA or regenerating them). Only their
         *     hashes are stored; every earlier code no longer works. M:LearningPlatform.Contracts.Identity.RecoveryCodesResponse.ToString hides them.
         */
        "LearningPlatform.Contracts.Identity.RecoveryCodesResponse": {
            recoveryCodes: string[];
        };
        /**
         * @description `POST /api/v1/me/2fa/recovery-codes`: re-authentication with the password and a current TOTP code (S2.5-8).
         *                 M:LearningPlatform.Contracts.Identity.RegenerateRecoveryCodesRequest.ToString hides both.
         */
        "LearningPlatform.Contracts.Identity.RegenerateRecoveryCodesRequest": {
            password: string;
            code: string;
        };
        /**
         * @description The complete new class set of an account (S4.3, `PUT /api/v1/users/{id}/class-access`): the class assignments
         *     of an AcademicAdmin or Marketing account, or the approved class access of a Student.
         */
        "LearningPlatform.Contracts.Identity.ReplaceClassAccessRequest": {
            /** @description Canonical class ids, without duplicates; an empty list removes every class. */
            classIds?: string[] | null;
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
         * @description One of the four fixed roles with the permissions it holds now (S2.1c, `GET /roles`). SuperAdmin always
         *     holds every permission and is not editable (decision 2); AcademicAdmin and Marketing hold their stored
         *     permissions and are editable; Student holds none and is not editable. The interface shows translated role names,
         *     keyed by LearningPlatform.Contracts.Identity.RoleResponse.Name.
         */
        "LearningPlatform.Contracts.Identity.RoleResponse": {
            /**
             * Format: uuid
             * @description The fixed role id.
             */
            id: string;
            /** @description Stable role name, e.g. `AcademicAdmin`; never a user-facing label. */
            name: string;
            /** @description Whether `PUT /roles/{id}/permissions` accepts this role. */
            isEditable: boolean;
            /** @description Permission codes, in catalog order. */
            permissions: string[];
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
        /** @description A Student's declared and primary class, as stored (S4.4, owner decision D-1). Read-only. */
        "LearningPlatform.Contracts.Identity.StudentClassProfileResponse": {
            /**
             * Format: uuid
             * @description The class the Student declared, or `null`. Descriptive only: it never grants access.
             */
            declaredClassId?: string | null;
            /**
             * Format: uuid
             * @description The primary class, or `null`; always one of the approved classes (enforced by the database).
             */
            primaryClassId?: string | null;
        };
        /**
         * @description `202` answer of `POST /api/v1/auth/login` for a SuperAdmin (S2.5): the password was correct, but no
         *                 session exists yet. The intermediate challenge is only in the HttpOnly `lp_2fa` cookie, never in the body.
         */
        "LearningPlatform.Contracts.Identity.TwoFactorChallengeResponse": {
            /** @description `verify` (enter a code: `POST /auth/2fa/verify`) or `setup` (enroll first: `POST /me/2fa/setup`). */
            step: string;
            /**
             * Format: date-time
             * @description When the challenge ends (5 minutes after the password check); then sign in again.
             */
            expiresAt: string;
        };
        /** @description `POST /api/v1/me/2fa/enable`: the first code from the authenticator app. M:LearningPlatform.Contracts.Identity.TwoFactorEnableRequest.ToString hides it. */
        "LearningPlatform.Contracts.Identity.TwoFactorEnableRequest": {
            code: string;
        };
        /**
         * @description `200` answer of `POST /api/v1/me/2fa/setup`: the new TOTP secret, shown only here and only once (for the
         *                 authenticator app), and when the enrollment step ends. M:LearningPlatform.Contracts.Identity.TwoFactorSetupResponse.ToString hides the secret.
         */
        "LearningPlatform.Contracts.Identity.TwoFactorSetupResponse": {
            /** @description The shared secret, base32 (RFC 4648, no padding). */
            secret: string;
            /** @description The `otpauth://totp/…` URI with the secret and the approved parameters (SHA1, 6 digits, 30 s). */
            otpAuthUri: string;
            /**
             * Format: date-time
             * @description When the enrollment step ends (the challenge's original 5-minute expiry).
             */
            expiresAt: string;
        };
        /**
         * @description `POST /api/v1/auth/2fa/verify`: exactly one of Code (the 6-digit TOTP code) or
         *                 RecoveryCode (one of the one-time recovery codes). M:LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest.ToString hides both.
         */
        "LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest": {
            code?: string | null;
            recoveryCode?: string | null;
        };
        "LearningPlatform.Contracts.Identity.UpdateLanguageRequest": {
            /** @description An enabled language code (`bn`, `en`), or `null` to follow the platform default. */
            language?: string | null;
        };
        /** @description The complete new permission set of a role (S2.1c, `PUT /roles/{id}/permissions`). */
        "LearningPlatform.Contracts.Identity.UpdateRolePermissionsRequest": {
            /** @description Permission codes; an empty list removes every permission. */
            permissions?: string[] | null;
        };
        /** @description An account's class access (S4.3, SZ-04; S4.4 adds the effective classes and the Student fields). */
        "LearningPlatform.Contracts.Identity.UserClassAccessResponse": {
            /**
             * Format: uuid
             * @description The account.
             */
            userId: string;
            /** @description The account's role: `AcademicAdmin`, `Marketing` or `Student`. */
            role: string;
            /**
             * @description The stored classes in grade order: the assignments of an AcademicAdmin or Marketing account, or the approved (not
             *     revoked) classes of a Student. Stored access is necessary but not sufficient.
             */
            classIds: string[];
            /**
             * @description The classes the stored access gives now, in grade order, decided by the server with the class-scope rules (S4.2): all
             *     of ClassIds while the account is usable (active, or a suspension that has ended; not deleted; a
             *     Student also needs a confirmed email), otherwise none (owner decisions D-D, D-2).
             */
            effectiveClassIds: string[];
            /** @description A Student's declared and primary class; `null` for every other role (owner decision D-1). */
            student?: components["schemas"]["LearningPlatform.Contracts.Identity.StudentClassProfileResponse"] | null;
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
        /**
         * @description `PUT /me/notes/{itemId}`: creates the Student's note on a lesson (`Version` omitted or `null`) or replaces
         *                 its text (`Version`: the version last read; a stale one is `409 student_tools.note.version_conflict`). Plain
         *                 text, trimmed and NFC-normalized, 1–5,000 characters.
         */
        "LearningPlatform.Contracts.StudentTools.SaveStudentNoteRequest": {
            body: string;
            /** Format: int32 */
            version?: number | null;
        };
        /**
         * @description One bookmark. `Kind`: `Lesson`, `Quiz` or `Test`; `State`: `Available`, `Locked` or
         *     `Unavailable`. `Title`, `Language`, `IsFallback`, `SubjectId` and `LessonKind` are
         *     `null` for an Unavailable target. `TargetId`, `ClassId` and `Grade` are `null` too when the
         *     bookmark's class is no longer approved: such a placeholder says nothing of its target or class and can only be removed
         *     (`DELETE /me/bookmarks/{id}`). `SubjectId` is the target's subject (`null` for a class-wide quiz or
         *     test); `LessonKind` is a lesson's kind (`Video` for a video lesson).
         */
        "LearningPlatform.Contracts.StudentTools.StudentBookmarkResponse": {
            /** Format: uuid */
            id: string;
            kind: string;
            /** Format: uuid */
            targetId?: string | null;
            /** Format: uuid */
            classId?: string | null;
            /** Format: int32 */
            grade?: number | null;
            state: string;
            title?: string | null;
            language?: string | null;
            isFallback?: boolean | null;
            /** Format: uuid */
            subjectId?: string | null;
            lessonKind?: string | null;
            /** Format: date-time */
            createdAt: string;
        };
        /** @description Whether the Student has bookmarked one target (the bookmark toggle). */
        "LearningPlatform.Contracts.StudentTools.StudentBookmarkStatusResponse": {
            bookmarked: boolean;
            /** Format: uuid */
            bookmarkId?: string | null;
            /** Format: date-time */
            createdAt?: string | null;
        };
        /**
         * @description The Student's note on one lesson. `Id` is the note's own id (for `DELETE /me/notes/by-id/{id}`).
         *     `LessonState`: `Available`, `Locked` or `Unavailable`; `LessonTitle`, `Language`,
         *     `IsFallback` and `SubjectId` are `null` when the lesson is Unavailable. The body is the Student's own
         *     plain text. `ItemId`, `ClassId`, `Grade`, `Body` and `Version` are `null` only in the
         *     unfiltered list, for a note whose class is no longer approved: such a placeholder (`LessonState``Unavailable`) says nothing of its text, lesson or class and can only be deleted by its id.
         */
        "LearningPlatform.Contracts.StudentTools.StudentNoteResponse": {
            /** Format: uuid */
            id: string;
            /** Format: uuid */
            itemId?: string | null;
            /** Format: uuid */
            classId?: string | null;
            /** Format: int32 */
            grade?: number | null;
            body?: string | null;
            /** Format: int32 */
            version?: number | null;
            /** Format: date-time */
            createdAt: string;
            /** Format: date-time */
            updatedAt: string;
            lessonState: string;
            lessonTitle?: string | null;
            language?: string | null;
            isFallback?: boolean | null;
            /** Format: uuid */
            subjectId?: string | null;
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
