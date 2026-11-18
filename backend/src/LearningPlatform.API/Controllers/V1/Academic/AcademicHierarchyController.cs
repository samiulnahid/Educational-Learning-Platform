using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Academic.Hierarchy;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Academic;

/// <summary>
/// Chapter, topic and subtopic administration (L1.2b; L1-B §6, §7, §9), with the subject conventions: every endpoint
/// requires <c>academic.manage</c>; publishing and unpublishing also <c>academic.publish</c>, and archiving a Published
/// item checks it in the handler. Items outside the caller's class scope are answered as not found. Writes need a
/// frontend Origin and a CSRF token, take the current <c>version</c> (409 <c>academic.node.version_conflict</c> when
/// stale) and are audited in the same transaction. Their text lives only in translations, so there is no update of the
/// item itself, and the parent never changes. Nothing is ever hard-deleted; nothing is cached.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/academic")]
public sealed class AcademicHierarchyController : ApiControllerBase
{
    // ---- Chapters ----

    /// <summary>The chapters of a subject in display order (filters: status, missing language).</summary>
    [HttpGet("subjects/{parentId:guid}/chapters")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> ListChapters(
        Guid parentId, [FromQuery] AcademicNodeListRequest request, [FromServices] ListNodesHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Chapter, parentId, request, cancellationToken));

    /// <summary>Creates a Draft chapter at the end of the subject's list (422 when the subject is archived or holds 100).</summary>
    [HttpPost("subjects/{parentId:guid}/chapters")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> CreateChapter(
        Guid parentId, CreateAcademicNodeRequest request, [FromServices] CreateNodeHandler handler, CancellationToken cancellationToken) =>
        CreatedNode("chapters", await handler.HandleAsync(AcademicNodeKind.Chapter, parentId, request, cancellationToken));

    /// <summary>Rewrites the order of the subject's chapters; the answer is the new list.</summary>
    [HttpPut("subjects/{parentId:guid}/chapters/order")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> ReorderChapters(
        Guid parentId, ReorderAcademicNodesRequest request, [FromServices] ReorderNodesHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Chapter, parentId, request, cancellationToken));

    /// <summary>One chapter with its translations and ancestors.</summary>
    [HttpGet("chapters/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> GetChapter(
        Guid id, [FromServices] GetNodeHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Chapter, id, cancellationToken));

    /// <summary>Adds (no version) or replaces (its version) the translation of one enabled language.</summary>
    [HttpPut("chapters/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> SaveChapterTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, SaveAcademicTranslationRequest request,
        [FromServices] SaveNodeTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Chapter, id, route.LanguageCode, request, cancellationToken));

    /// <summary>Removes one translation (its version in the query); a required one of a Published chapter cannot be removed.</summary>
    [HttpDelete("chapters/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RemoveChapterTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, [FromQuery] AcademicVersionQuery query,
        [FromServices] RemoveNodeTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Chapter, id, route.LanguageCode, query, cancellationToken));

    /// <summary>Draft → Published (not under an archived subject). Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("chapters/{id:guid}/publish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> PublishChapter(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.PublishAsync(AcademicNodeKind.Chapter, id, request, cancellationToken));

    /// <summary>Published → Draft. Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("chapters/{id:guid}/unpublish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> UnpublishChapter(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnpublishAsync(AcademicNodeKind.Chapter, id, request, cancellationToken));

    /// <summary>Draft or Published → Archived (a Published chapter also needs <c>academic.publish</c>, else 403).</summary>
    [HttpPost("chapters/{id:guid}/archive")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> ArchiveChapter(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveAsync(AcademicNodeKind.Chapter, id, request, cancellationToken));

    /// <summary>Archived → Draft (not under an archived subject).</summary>
    [HttpPost("chapters/{id:guid}/restore")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RestoreChapter(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.RestoreAsync(AcademicNodeKind.Chapter, id, request, cancellationToken));

    /// <summary>Soft-deletes a never-published Draft chapter without children (<c>204</c>); never a hard delete.</summary>
    [HttpDelete("chapters/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> DeleteChapter(
        Guid id, [FromQuery] AcademicVersionQuery query, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        NoContentOr(await handler.DeleteAsync(AcademicNodeKind.Chapter, id, query, cancellationToken));

    // ---- Topics ----

    /// <summary>The topics of a chapter in display order (filters: status, missing language).</summary>
    [HttpGet("chapters/{parentId:guid}/topics")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> ListTopics(
        Guid parentId, [FromQuery] AcademicNodeListRequest request, [FromServices] ListNodesHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Topic, parentId, request, cancellationToken));

    /// <summary>Creates a Draft topic at the end of the chapter's list (422 when the chapter is archived or holds 100).</summary>
    [HttpPost("chapters/{parentId:guid}/topics")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> CreateTopic(
        Guid parentId, CreateAcademicNodeRequest request, [FromServices] CreateNodeHandler handler, CancellationToken cancellationToken) =>
        CreatedNode("topics", await handler.HandleAsync(AcademicNodeKind.Topic, parentId, request, cancellationToken));

    /// <summary>Rewrites the order of the chapter's topics; the answer is the new list.</summary>
    [HttpPut("chapters/{parentId:guid}/topics/order")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> ReorderTopics(
        Guid parentId, ReorderAcademicNodesRequest request, [FromServices] ReorderNodesHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Topic, parentId, request, cancellationToken));

    /// <summary>One topic with its translations and ancestors.</summary>
    [HttpGet("topics/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> GetTopic(
        Guid id, [FromServices] GetNodeHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Topic, id, cancellationToken));

    /// <summary>Adds (no version) or replaces (its version) the translation of one enabled language.</summary>
    [HttpPut("topics/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> SaveTopicTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, SaveAcademicTranslationRequest request,
        [FromServices] SaveNodeTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Topic, id, route.LanguageCode, request, cancellationToken));

    /// <summary>Removes one translation (its version in the query); a required one of a Published topic cannot be removed.</summary>
    [HttpDelete("topics/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RemoveTopicTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, [FromQuery] AcademicVersionQuery query,
        [FromServices] RemoveNodeTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Topic, id, route.LanguageCode, query, cancellationToken));

    /// <summary>Draft → Published (not under an archived chapter). Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("topics/{id:guid}/publish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> PublishTopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.PublishAsync(AcademicNodeKind.Topic, id, request, cancellationToken));

    /// <summary>Published → Draft. Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("topics/{id:guid}/unpublish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> UnpublishTopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnpublishAsync(AcademicNodeKind.Topic, id, request, cancellationToken));

    /// <summary>Draft or Published → Archived (a Published topic also needs <c>academic.publish</c>, else 403).</summary>
    [HttpPost("topics/{id:guid}/archive")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> ArchiveTopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveAsync(AcademicNodeKind.Topic, id, request, cancellationToken));

    /// <summary>Archived → Draft (not under an archived chapter).</summary>
    [HttpPost("topics/{id:guid}/restore")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RestoreTopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.RestoreAsync(AcademicNodeKind.Topic, id, request, cancellationToken));

    /// <summary>Soft-deletes a never-published Draft topic without children (<c>204</c>); never a hard delete.</summary>
    [HttpDelete("topics/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> DeleteTopic(
        Guid id, [FromQuery] AcademicVersionQuery query, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        NoContentOr(await handler.DeleteAsync(AcademicNodeKind.Topic, id, query, cancellationToken));

    // ---- Subtopics ----

    /// <summary>The subtopics of a topic in display order (filters: status, missing language).</summary>
    [HttpGet("topics/{parentId:guid}/subtopics")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> ListSubtopics(
        Guid parentId, [FromQuery] AcademicNodeListRequest request, [FromServices] ListNodesHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Subtopic, parentId, request, cancellationToken));

    /// <summary>Creates a Draft subtopic at the end of the topic's list (422 when the topic is archived or holds 100).</summary>
    [HttpPost("topics/{parentId:guid}/subtopics")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> CreateSubtopic(
        Guid parentId, CreateAcademicNodeRequest request, [FromServices] CreateNodeHandler handler, CancellationToken cancellationToken) =>
        CreatedNode("subtopics", await handler.HandleAsync(AcademicNodeKind.Subtopic, parentId, request, cancellationToken));

    /// <summary>Rewrites the order of the topic's subtopics; the answer is the new list.</summary>
    [HttpPut("topics/{parentId:guid}/subtopics/order")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> ReorderSubtopics(
        Guid parentId, ReorderAcademicNodesRequest request, [FromServices] ReorderNodesHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Subtopic, parentId, request, cancellationToken));

    /// <summary>One subtopic with its translations and ancestors.</summary>
    [HttpGet("subtopics/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> GetSubtopic(
        Guid id, [FromServices] GetNodeHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Subtopic, id, cancellationToken));

    /// <summary>Adds (no version) or replaces (its version) the translation of one enabled language.</summary>
    [HttpPut("subtopics/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> SaveSubtopicTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, SaveAcademicTranslationRequest request,
        [FromServices] SaveNodeTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Subtopic, id, route.LanguageCode, request, cancellationToken));

    /// <summary>Removes one translation (its version in the query); a required one of a Published subtopic cannot be removed.</summary>
    [HttpDelete("subtopics/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RemoveSubtopicTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, [FromQuery] AcademicVersionQuery query,
        [FromServices] RemoveNodeTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(AcademicNodeKind.Subtopic, id, route.LanguageCode, query, cancellationToken));

    /// <summary>Draft → Published (not under an archived topic). Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("subtopics/{id:guid}/publish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> PublishSubtopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.PublishAsync(AcademicNodeKind.Subtopic, id, request, cancellationToken));

    /// <summary>Published → Draft. Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("subtopics/{id:guid}/unpublish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> UnpublishSubtopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnpublishAsync(AcademicNodeKind.Subtopic, id, request, cancellationToken));

    /// <summary>Draft or Published → Archived (a Published subtopic also needs <c>academic.publish</c>, else 403).</summary>
    [HttpPost("subtopics/{id:guid}/archive")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> ArchiveSubtopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveAsync(AcademicNodeKind.Subtopic, id, request, cancellationToken));

    /// <summary>Archived → Draft (not under an archived topic).</summary>
    [HttpPost("subtopics/{id:guid}/restore")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RestoreSubtopic(
        Guid id, AcademicVersionRequest request, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.RestoreAsync(AcademicNodeKind.Subtopic, id, request, cancellationToken));

    /// <summary>Soft-deletes a never-published Draft subtopic without children (<c>204</c>); never a hard delete.</summary>
    [HttpDelete("subtopics/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> DeleteSubtopic(
        Guid id, [FromQuery] AcademicVersionQuery query, [FromServices] NodeLifecycleHandler handler, CancellationToken cancellationToken) =>
        NoContentOr(await handler.DeleteAsync(AcademicNodeKind.Subtopic, id, query, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    private ActionResult<AcademicNodeDetailResponse> CreatedNode(string segment, Result<AcademicNodeDetailResponse> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : Created($"/api/v1/academic/{segment}/{result.Value.Node.Id}", result.Value);
    }

    private IActionResult NoContentOr(Result result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : NoContent();
    }
}
