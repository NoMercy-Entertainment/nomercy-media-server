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

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace NoMercy.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NoTernaryCodeFixProvider))]
[Shared]
public sealed class NoTernaryCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(DiagnosticIds.NoTernary);

    // One structural rewrite per document, like NamedArgumentsCodeFixProvider: a chain of
    // ?: spans several diagnostics and must become a single switch, which per-diagnostic
    // documents merged by a text diff cannot express.
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(FixAllInDocumentAsync);

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        Diagnostic diagnostic = context.Diagnostics[0];

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Replace ?: with a switch expression",
                createChangedDocument: ct =>
                    FixDocumentAsync(context.Document, ImmutableArray.Create(diagnostic), ct),
                equivalenceKey: nameof(NoTernaryCodeFixProvider)
            ),
            diagnostic
        );

        return Task.CompletedTask;
    }

    private static async Task<Document?> FixAllInDocumentAsync(
        FixAllContext fixAllContext,
        Document document,
        ImmutableArray<Diagnostic> diagnostics
    ) =>
        await FixDocumentAsync(document, diagnostics, fixAllContext.CancellationToken)
            .ConfigureAwait(false);

    private static async Task<Document> FixDocumentAsync(
        Document document,
        ImmutableArray<Diagnostic> diagnostics,
        CancellationToken ct
    )
    {
        if (diagnostics.IsEmpty)
            return document;

        SyntaxNode? root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        SemanticModel? semanticModel = await document
            .GetSemanticModelAsync(ct)
            .ConfigureAwait(false);
        if (root is null || semanticModel is null)
            return document;

        HashSet<TextSpan> targets = new();
        foreach (Diagnostic diagnostic in diagnostics)
            targets.Add(diagnostic.Location.SourceSpan);

        TernaryToSwitchRewriter rewriter = new(semanticModel, targets, ct);

        return document.WithSyntaxRoot(rewriter.Visit(root));
    }
}
