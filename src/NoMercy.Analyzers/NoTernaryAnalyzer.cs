// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace NoMercy.Analyzers;

/// <summary>
/// NT0001 reports every <c>condition ? a : b</c>. Null-conditional access (<c>?.</c>),
/// null-coalescing (<c>??</c>) and nullable types are different syntax and stay allowed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
[SuppressMessage(category: "MicrosoftCodeAnalysisCorrectness", checkId: "RS1038")]
public sealed class NoTernaryAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule =
        DiagnosticDescriptors.ReplaceTernaryWithSwitch;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeConditional, SyntaxKind.ConditionalExpression);
    }

    private static void AnalyzeConditional(SyntaxNodeAnalysisContext context)
    {
        if (IsMigrationFile(context.Node.SyntaxTree.FilePath))
            return;

        if (IsInsideExpressionTree(context))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, context.Node.GetLocation()));
    }

    // Expression trees cannot hold a switch expression (CS8514), so no fix exists there.
    private static bool IsInsideExpressionTree(SyntaxNodeAnalysisContext context)
    {
        foreach (SyntaxNode ancestor in context.Node.Ancestors())
        {
            if (ancestor is not LambdaExpressionSyntax lambda)
                continue;

            ITypeSymbol? converted = context
                .SemanticModel.GetTypeInfo(lambda, context.CancellationToken)
                .ConvertedType;

            if (
                converted?.OriginalDefinition.ToDisplayString()
                == "System.Linq.Expressions.Expression<TDelegate>"
            )
                return true;
        }

        return false;
    }

    private static bool IsMigrationFile(string filePath) =>
        filePath.Contains("/Migrations/", StringComparison.Ordinal)
        || filePath.Contains("\\Migrations\\", StringComparison.Ordinal);
}
