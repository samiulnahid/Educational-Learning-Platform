using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace LearningPlatform.API.Common.Uploads;

/// <summary>
/// For actions that read a <c>multipart/form-data</c> body themselves, as a stream (OB-61 uploads). MVC's form value
/// providers would otherwise read and buffer the whole form (files spooled to disk) before the action runs, so the
/// action could neither check the upload as it arrives nor stop reading at the size limit. Removing them leaves the
/// body unread; route and query values still bind.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class StreamedUploadAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var factories = context.ValueProviderFactories;
        factories.RemoveType<FormValueProviderFactory>();
        factories.RemoveType<FormFileValueProviderFactory>();
        factories.RemoveType<JQueryFormValueProviderFactory>();
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
