using System.Reflection;
using System.Text.RegularExpressions;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Architecture;

/// <summary>
/// G1 Email Outbox, S1 (review M2) and S2, what this project can see: Notification's Application layer (its namespace and
/// every sub-namespace, such as the S2 dispatcher's) uses exactly two Identity Application types, the interfaces
/// <see cref="IAccountRowLock"/> (S1 enqueue) and <see cref="IAccountTokenDispatchCheck"/> (S2 dispatch; widened
/// deliberately, owner decision 10), and exactly one Identity Domain type, <see cref="AccountTokenPurpose"/>; and no
/// Notification source file names Identity's tables in SQL (CLAUDE.md §4: modules talk through Application-level
/// interfaces, as Content does through <c>IAcademicAnchors</c>). This project does not reference Infrastructure, so it
/// cannot inspect Infrastructure types: that Notification's Infrastructure code uses no Identity Infrastructure type is
/// proven by the integration test <c>NotificationInfrastructureBoundaryTests</c>.
/// </summary>
public sealed class NotificationModuleBoundaryTests
{
    private const string NotificationNamespace = "LearningPlatform.Application.Notification";
    private const string IdentityNamespace = "LearningPlatform.Application.Identity";
    private const string IdentityDomainNamespace = "LearningPlatform.Domain.Identity";

    /// <summary>A SQL reference to a table, view or function of the <c>identity</c> schema (e.g. <c>identity.users</c>).</summary>
    private static readonly Regex IdentitySchemaReference = new(@"\bidentity\.[a-z_]+", RegexOptions.CultureInvariant);

    [Fact]
    public void NotificationApplication_UsesOnlyTheApprovedIdentityTypes()
    {
        var notificationTypes = typeof(INotificationOutbox).Assembly.GetTypes()
            .Where(type => IsIn(type, NotificationNamespace))
            .ToList();
        var used = notificationTypes.SelectMany(ReferencedTypes).Distinct().ToList();

        Assert.NotEmpty(notificationTypes);
        Assert.Contains(notificationTypes, type => type.Namespace == NotificationNamespace + ".Dispatch");
        Assert.Equal(
            [typeof(IAccountTokenDispatchCheck).FullName, typeof(IAccountRowLock).FullName], // ordinal: "AccountTokens" < "Accounts"
            used.Where(type => IsIn(type, IdentityNamespace)).Select(type => type.FullName).Order(StringComparer.Ordinal));
        Assert.Equal([typeof(AccountTokenPurpose)], used.Where(type => IsIn(type, IdentityDomainNamespace)));
    }

    [Fact]
    public void TheOutbox_LocksTheRecipientThroughIdentity_AndItsRepositoryHasNoLockOfItsOwn()
    {
        var outbox = typeof(INotificationOutbox).Assembly.GetType($"{NotificationNamespace}.NotificationOutbox", throwOnError: true)!;

        var parameters = Assert.Single(outbox.GetConstructors()).GetParameters().Select(parameter => parameter.ParameterType);

        Assert.Contains(typeof(IAccountRowLock), parameters);
        Assert.Equal(
            [nameof(IOutboxMessageRepository.AddAsync), nameof(IOutboxMessageRepository.CancelActiveAsync)],
            typeof(IOutboxMessageRepository).GetMethods().Select(method => method.Name).Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// The SQL of the Notification module never names Identity's schema. The recipient row lock lives in Identity
    /// (<c>Infrastructure/Identity/Users/AccountRowLock.cs</c>); the recipient foreign key is EF configuration, not SQL.
    /// </summary>
    [Fact]
    public void NotificationSources_NeverReferenceTheIdentitySchema()
    {
        var source = Path.Combine(BackendRoot(), "src");
        var files = new[]
            {
                Path.Combine(source, "LearningPlatform.Domain", "Notification"),
                Path.Combine(source, "LearningPlatform.Application", "Notification"),
                Path.Combine(source, "LearningPlatform.Infrastructure", "Notification"),
                Path.Combine(source, "LearningPlatform.Infrastructure", "Persistence", "Configurations", "Notification"),
            }
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            .ToList();

        var offending = files.Where(file => IdentitySchemaReference.IsMatch(File.ReadAllText(file))).ToList();

        Assert.True(files.Count >= 8, $"Expected the Notification sources, found {files.Count} files.");
        Assert.Empty(offending);
        Assert.Matches(IdentitySchemaReference, File.ReadAllText(
            Path.Combine(source, "LearningPlatform.Infrastructure", "Identity", "Users", "AccountRowLock.cs")));
    }

    private static bool IsIn(Type type, string @namespace) =>
        type.Namespace is { } name && (name == @namespace || name.StartsWith(@namespace + ".", StringComparison.Ordinal));

    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var methods = type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all));
        return type.GetFields(all).Select(field => field.FieldType)
            .Concat(type.GetProperties(all).Select(property => property.PropertyType))
            .Concat(methods.SelectMany(method => method.GetParameters()).Select(parameter => parameter.ParameterType))
            .Concat(type.GetMethods(all).Select(method => method.ReturnType))
            .Concat(type.GetInterfaces())
            .SelectMany(Unwrap);
    }

    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.HasElementType)
        {
            return Unwrap(type.GetElementType()!);
        }

        return type.IsGenericType ? [type, .. type.GetGenericArguments().SelectMany(Unwrap)] : [type];
    }

    /// <summary>The <c>backend</c> folder: the nearest ancestor of the test output that holds <c>global.json</c>.</summary>
    private static string BackendRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "global.json")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The backend folder (global.json) was not found above the test output.");
    }
}
