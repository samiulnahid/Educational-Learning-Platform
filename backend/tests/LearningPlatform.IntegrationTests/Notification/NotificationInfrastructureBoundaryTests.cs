using System.Reflection;
using System.Reflection.Emit;
using LearningPlatform.Application.Identity.AccountTokens;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 Email Outbox, S1 (review Option B): no type of Notification's Infrastructure (<c>LearningPlatform.Infrastructure.Notification</c>,
/// including compiler-generated ones) uses a type of Identity's Infrastructure (<c>LearningPlatform.Infrastructure.Identity…</c>):
/// not in a signature, a field, a base type or an interface, and not inside a method body (calls, field access, type
/// tokens, read from the IL). Notification reaches Identity only through Identity's Application interfaces. This lives
/// in the integration tests because only they reference the Infrastructure assembly. A positive control proves the scan
/// does find such a use (Identity's own <c>AccountTokenFormat</c> calls the internal <c>OpaqueToken</c>).
/// </summary>
public sealed class NotificationInfrastructureBoundaryTests
{
    private const string NotificationNamespace = "LearningPlatform.Infrastructure.Notification";
    private const string IdentityNamespace = "LearningPlatform.Infrastructure.Identity";

    private static readonly Assembly Infrastructure = typeof(LearningPlatform.Infrastructure.DependencyInjection).Assembly;

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(opCode => opCode.Value);

    [Fact]
    public void NotificationInfrastructure_UsesNoIdentityInfrastructureType()
    {
        var notificationTypes = Infrastructure.GetTypes()
            .Where(type => IsIn(type, NotificationNamespace))
            .ToList();

        var offending = notificationTypes
            .SelectMany(type => ReferencedTypes(type).Where(used => IsIn(used, IdentityNamespace)).Select(used => $"{type.FullName} -> {used.FullName}"))
            .Distinct()
            .ToList();

        Assert.Contains(notificationTypes, type => type.Name == "DataProtectionAccountTokenPayloadProtector");
        Assert.Contains(notificationTypes, type => type.Name == "OutboxMessageRepository");
        Assert.Contains(notificationTypes, type => type.Name == "OutboxDispatchRepository");
        Assert.Empty(offending);
    }

    [Fact]
    public void ThePayloadProtector_ChecksTheTokenFormatThroughIdentitysApplicationInterface()
    {
        var protector = Infrastructure.GetType($"{NotificationNamespace}.DataProtectionAccountTokenPayloadProtector", throwOnError: true)!;

        Assert.Contains(typeof(IAccountTokenFormat), ReferencedTypes(protector));
        Assert.Contains(typeof(IAccountTokenFormat), Assert.Single(protector.GetConstructors()).GetParameters().Select(parameter => parameter.ParameterType));
    }

    /// <summary>
    /// G1 S2 (R-5): the email send path (<c>LearningPlatform.Infrastructure.Email</c>: the account emails, the senders, the
    /// links) never uses the database, so a provider call the dispatcher abandoned at its timeout cannot share the
    /// dispatcher's <c>AppDbContext</c> or start a transaction. A production provider (slice S7) must keep this true.
    /// </summary>
    [Fact]
    public void TheEmailSendPath_NeverUsesTheDatabase()
    {
        var emailTypes = Infrastructure.GetTypes().Where(type => IsIn(type, "LearningPlatform.Infrastructure.Email")).ToList();
        var forbidden = new[]
        {
            typeof(LearningPlatform.Infrastructure.Persistence.AppDbContext),
            typeof(Microsoft.EntityFrameworkCore.DbContext),
            typeof(LearningPlatform.Application.Common.Abstractions.ITransactionRunner),
        };

        var offending = emailTypes
            .SelectMany(type => ReferencedTypes(type).Where(used => forbidden.Contains(used) || IsIn(used, "Npgsql")).Select(used => $"{type.FullName} -> {used.FullName}"))
            .Distinct()
            .ToList();

        Assert.Contains(emailTypes, type => type.Name == "AccountEmails");
        Assert.Empty(offending);
        Assert.Contains(typeof(LearningPlatform.Infrastructure.Persistence.AppDbContext), // positive control: the scan sees a repository's context
            ReferencedTypes(Infrastructure.GetType($"{NotificationNamespace}.OutboxDispatchRepository", throwOnError: true)!));
    }

    /// <summary>Positive control: the scan finds a call to Identity's internal <c>OpaqueToken</c> inside a method body.</summary>
    [Fact]
    public void TheScan_FindsAnIdentityInternalUsedInsideAMethodBody()
    {
        var format = Infrastructure.GetType($"{IdentityNamespace}.AccountTokens.AccountTokenFormat", throwOnError: true)!;

        Assert.Contains(ReferencedTypes(format), type => type.FullName == $"{IdentityNamespace}.Sessions.OpaqueToken");
    }

    private static bool IsIn(Type type, string @namespace) =>
        type.Namespace is { } name && (name == @namespace || name.StartsWith(@namespace + ".", StringComparison.Ordinal));

    /// <summary>Every type <paramref name="type"/> uses: in its metadata and in the IL of its own methods.</summary>
    private static HashSet<Type> ReferencedTypes(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var used = new List<Type>();
        if (type.BaseType is { } baseType)
        {
            used.Add(baseType);
        }

        used.AddRange(type.GetInterfaces());
        used.AddRange(type.GetFields(all).Select(field => field.FieldType));
        used.AddRange(type.GetProperties(all).Select(property => property.PropertyType));
        foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
        {
            used.AddRange(method.GetParameters().Select(parameter => parameter.ParameterType));
            if (method is MethodInfo info)
            {
                used.Add(info.ReturnType);
            }

            used.AddRange(TypesUsedInBody(method));
        }

        return used.SelectMany(Unwrap).ToHashSet();
    }

    /// <summary>The types named by the method's IL: every field, method, type and token operand.</summary>
    private static List<Type> TypesUsedInBody(MethodBase method)
    {
        var used = new List<Type>();
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return used;
        }

        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method is MethodInfo { IsGenericMethod: true } generic ? generic.GetGenericArguments() : null;
        var position = 0;
        while (position < il.Length)
        {
            OpCode opCode;
            if (il[position] == 0xFE)
            {
                opCode = OpCodesByValue[unchecked((short)(0xFE00 | il[position + 1]))];
                position += 2;
            }
            else
            {
                opCode = OpCodesByValue[il[position]];
                position += 1;
            }

            switch (opCode.OperandType)
            {
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    var member = method.Module.ResolveMember(BitConverter.ToInt32(il, position), typeArguments, methodArguments);
                    switch (member)
                    {
                        case Type resolved:
                            used.Add(resolved);
                            break;
                        case FieldInfo field:
                            used.Add(field.DeclaringType!);
                            used.Add(field.FieldType);
                            break;
                        case MethodBase called:
                            used.Add(called.DeclaringType!);
                            used.AddRange(called.GetParameters().Select(parameter => parameter.ParameterType));
                            if (called is MethodInfo calledInfo)
                            {
                                used.Add(calledInfo.ReturnType);
                            }

                            break;
                    }

                    position += 4;
                    break;
                case OperandType.InlineSwitch:
                    position += 4 + (4 * BitConverter.ToInt32(il, position));
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    position += 8;
                    break;
                case OperandType.InlineBrTarget:
                case OperandType.InlineI:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.ShortInlineR:
                    position += 4;
                    break;
                case OperandType.InlineVar:
                    position += 2;
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    position += 1;
                    break;
            }
        }

        return used;
    }

    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.HasElementType)
        {
            return Unwrap(type.GetElementType()!);
        }

        return type.IsGenericType && !type.IsGenericTypeDefinition
            ? [type.GetGenericTypeDefinition(), .. type.GetGenericArguments().SelectMany(Unwrap)]
            : [type];
    }
}
