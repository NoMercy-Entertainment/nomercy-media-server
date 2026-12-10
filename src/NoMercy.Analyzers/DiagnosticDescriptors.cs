using Microsoft.CodeAnalysis;

namespace NoMercy.Analyzers;

public static class DiagnosticDescriptors
{
    public static readonly DiagnosticDescriptor RequireNamedArgumentsForComplexCalls = new(
        DiagnosticIds.RequireNamedArguments,
        Resources.RequireNamedArgumentsTitle,
        Resources.RequireNamedArgumentsMessageFormat,
        "Usage",
        DiagnosticSeverity.Warning,
        true,
        Resources.RequireNamedArgumentsDescription
    );

    public static readonly DiagnosticDescriptor CallbackParameterShouldBeRenamed = new(
        DiagnosticIds.CallbackParameter,
        Resources.CallbackParameterShouldBeRenamedTitle,
        Resources.CallbackParameterShouldBeRenamedMessageFormat,
        "Naming",
        DiagnosticSeverity.Warning,
        true,
        Resources.CallbackParameterShouldBeRenamedDescription
    );

    public static readonly DiagnosticDescriptor ReplaceTernaryWithSwitch = new(
        id: DiagnosticIds.NoTernary,
        title: "Use a switch expression instead of a ternary",
        messageFormat: "Use a switch expression instead of the ?: operator",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A switch expression reads better than ?: and a chain of ?: becomes one switch with all arms."
    );
}
