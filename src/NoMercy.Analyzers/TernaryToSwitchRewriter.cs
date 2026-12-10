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
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace NoMercy.Analyzers;

/// <summary>
/// Rewrites <c>c ? a : b</c> into <c>c switch { true => a, false => b }</c>, or into a
/// pattern switch on the compared value when the condition is a null, type, pattern or
/// constant test. A chain <c>c1 ? a : c2 ? b : d</c> becomes one switch with every arm.
/// </summary>
internal sealed class TernaryToSwitchRewriter(
    SemanticModel semanticModel,
    HashSet<TextSpan> targets,
    CancellationToken cancellationToken
) : CSharpSyntaxRewriter
{
    public override SyntaxNode? VisitConditionalExpression(ConditionalExpressionSyntax node)
    {
        if (!targets.Contains(node.Span) || node.WhenTrue is RefExpressionSyntax)
            return base.VisitConditionalExpression(node);

        List<ConditionalExpressionSyntax> chain = CollectChain(node);
        ExpressionSyntax finalElse = (ExpressionSyntax)
            Visit(Unwrap(chain[chain.Count - 1].WhenFalse))!;

        List<TernaryTest> tests = new();
        List<ExpressionSyntax> results = new();
        foreach (ConditionalExpressionSyntax link in chain)
        {
            tests.Add(ClassifyCondition(link.Condition));
            results.Add((ExpressionSyntax)Visit(link.WhenTrue)!);
        }

        SwitchExpressionSyntax switchExpression =
            tests.Count == 1
                ? BuildSingle(tests[0], results[0], finalElse)
                : BuildChain(tests, results, finalElse);

        return switchExpression
            .WithAdditionalAnnotations(Formatter.Annotation)
            .WithTriviaFrom(node);
    }

    private static List<ConditionalExpressionSyntax> CollectChain(ConditionalExpressionSyntax head)
    {
        List<ConditionalExpressionSyntax> chain = [head];
        ConditionalExpressionSyntax current = head;

        while (
            Unwrap(current.WhenFalse) is ConditionalExpressionSyntax next
            && next.WhenTrue is not RefExpressionSyntax
        )
        {
            chain.Add(next);
            current = next;
        }

        return chain;
    }

    private static ExpressionSyntax Unwrap(ExpressionSyntax expression)
    {
        ExpressionSyntax current = expression;
        while (current is ParenthesizedExpressionSyntax parenthesized)
            current = parenthesized.Expression;

        return current is ConditionalExpressionSyntax ? current : expression;
    }

    private TernaryTest ClassifyCondition(ExpressionSyntax condition)
    {
        ExpressionSyntax stripped = condition;
        while (stripped is ParenthesizedExpressionSyntax parenthesized)
            stripped = parenthesized.Expression;

        switch (stripped)
        {
            case BinaryExpressionSyntax binary
                when binary.IsKind(SyntaxKind.EqualsExpression)
                    || binary.IsKind(SyntaxKind.NotEqualsExpression):
            {
                bool negated = binary.IsKind(SyntaxKind.NotEqualsExpression);

                if (TryConstantOperand(binary.Left, binary.Right, out ExpressionSyntax? constant))
                    return Pattern(binary.Left, constant!, negated);

                if (TryConstantOperand(binary.Right, binary.Left, out constant))
                    return Pattern(binary.Right, constant!, negated);

                break;
            }

            case BinaryExpressionSyntax isType when isType.IsKind(SyntaxKind.IsExpression):
                return TernaryTest.ForPattern(
                    Visit(isType.Left) as ExpressionSyntax ?? isType.Left,
                    SyntaxFactory.TypePattern((TypeSyntax)isType.Right)
                );

            case IsPatternExpressionSyntax isPattern:
                return TernaryTest.ForPattern(
                    (ExpressionSyntax)Visit(isPattern.Expression)!,
                    (PatternSyntax)Visit(isPattern.Pattern)!
                );

            case PrefixUnaryExpressionSyntax negation
                when negation.IsKind(SyntaxKind.LogicalNotExpression):
                return TernaryTest.ForBoolean((ExpressionSyntax)Visit(negation.Operand)!, true);
        }

        ExpressionSyntax visited = (ExpressionSyntax)Visit(condition)!;

        return DeclaresVariable(condition)
            ? TernaryTest.ForGuard(visited)
            : TernaryTest.ForBoolean(visited, false);
    }

    // A variable declared in the condition is only definitely assigned in a `when` guard.
    private static bool DeclaresVariable(ExpressionSyntax condition)
    {
        foreach (SyntaxNode node in condition.DescendantNodesAndSelf())
        {
            if (node is SingleVariableDesignationSyntax or DeclarationExpressionSyntax)
                return true;
        }

        return false;
    }

    private TernaryTest Pattern(ExpressionSyntax subject, ExpressionSyntax constant, bool negated)
    {
        PatternSyntax pattern = SyntaxFactory.ConstantPattern(
            ((ExpressionSyntax)Visit(constant)!).WithoutTrivia()
        );

        if (negated)
            pattern = SyntaxFactory.UnaryPattern(pattern);

        return TernaryTest.ForPattern((ExpressionSyntax)Visit(subject)!, pattern);
    }

    // The constant side must read as a pattern: a literal, a name, or a negative number.
    private bool TryConstantOperand(
        ExpressionSyntax subject,
        ExpressionSyntax candidate,
        out ExpressionSyntax? constant
    )
    {
        constant = null;

        if (candidate.IsKind(SyntaxKind.NullLiteralExpression))
        {
            constant = candidate;
            return true;
        }

        bool readsAsPattern =
            candidate is LiteralExpressionSyntax
            || candidate is IdentifierNameSyntax
            || candidate is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax }
            || candidate
                is PrefixUnaryExpressionSyntax { Operand: LiteralExpressionSyntax } negative
                && negative.IsKind(SyntaxKind.UnaryMinusExpression);

        if (!readsAsPattern)
            return false;

        if (!semanticModel.GetConstantValue(candidate, cancellationToken).HasValue)
            return false;

        if (semanticModel.GetConstantValue(subject, cancellationToken).HasValue)
            return false;

        constant = candidate;
        return true;
    }

    private static SwitchExpressionSyntax BuildSingle(
        TernaryTest test,
        ExpressionSyntax whenTrue,
        ExpressionSyntax whenFalse
    )
    {
        if (test.IsGuard)
        {
            return Switch(
                SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression),
                SyntaxFactory.SwitchExpressionArm(
                    SyntaxFactory.DiscardPattern(),
                    SyntaxFactory.WhenClause(test.AsCondition()),
                    whenTrue.WithoutTrivia()
                ),
                Arm(SyntaxFactory.DiscardPattern(), whenFalse)
            );
        }

        if (test.Pattern is null)
        {
            ExpressionSyntax first = test.Negated ? whenFalse : whenTrue;
            ExpressionSyntax second = test.Negated ? whenTrue : whenFalse;

            return Switch(
                Governing(test.Subject),
                Arm(BoolPattern(true), first),
                Arm(BoolPattern(false), second)
            );
        }

        return Switch(
            Governing(test.Subject),
            Arm(test.Pattern, whenTrue),
            Arm(SyntaxFactory.DiscardPattern(), whenFalse)
        );
    }

    private static SwitchExpressionSyntax BuildChain(
        List<TernaryTest> tests,
        List<ExpressionSyntax> results,
        ExpressionSyntax finalElse
    )
    {
        bool sameSubject = true;
        foreach (TernaryTest test in tests)
        {
            if (
                test.Pattern is null
                || !SyntaxFactory.AreEquivalent(test.Subject, tests[0].Subject)
            )
                sameSubject = false;
        }

        List<SwitchExpressionArmSyntax> arms = new();

        for (int index = 0; index < tests.Count; index++)
        {
            arms.Add(
                sameSubject
                    ? Arm(tests[index].Pattern!, results[index])
                    : SyntaxFactory.SwitchExpressionArm(
                        SyntaxFactory.DiscardPattern(),
                        SyntaxFactory.WhenClause(tests[index].AsCondition()),
                        results[index]
                    )
            );
        }

        arms.Add(Arm(SyntaxFactory.DiscardPattern(), finalElse));

        ExpressionSyntax governing = sameSubject
            ? Governing(tests[0].Subject)
            : SyntaxFactory.LiteralExpression(SyntaxKind.TrueLiteralExpression);

        return SyntaxFactory.SwitchExpression(governing, SyntaxFactory.SeparatedList(arms));
    }

    private static SwitchExpressionSyntax Switch(
        ExpressionSyntax governing,
        params SwitchExpressionArmSyntax[] arms
    ) => SyntaxFactory.SwitchExpression(governing, SyntaxFactory.SeparatedList(arms));

    private static SwitchExpressionArmSyntax Arm(PatternSyntax pattern, ExpressionSyntax result) =>
        SyntaxFactory.SwitchExpressionArm(pattern.WithoutTrivia(), result.WithoutTrivia());

    private static PatternSyntax BoolPattern(bool value) =>
        SyntaxFactory.ConstantPattern(
            SyntaxFactory.LiteralExpression(
                value ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression
            )
        );

    // A switch expression binds tighter than binary operators, so anything past a
    // primary or unary expression needs its own parentheses to stay the whole subject.
    private static ExpressionSyntax Governing(ExpressionSyntax subject)
    {
        ExpressionSyntax bare = subject.WithoutTrivia();

        bool bindsTightEnough =
            bare is IdentifierNameSyntax
            || bare is GenericNameSyntax
            || bare is MemberAccessExpressionSyntax
            || bare is InvocationExpressionSyntax
            || bare is ElementAccessExpressionSyntax
            || bare is ParenthesizedExpressionSyntax
            || bare is ConditionalAccessExpressionSyntax
            || bare is ThisExpressionSyntax
            || bare is LiteralExpressionSyntax
            || bare is ObjectCreationExpressionSyntax
            || bare is PostfixUnaryExpressionSyntax
            || bare is PrefixUnaryExpressionSyntax;

        return bindsTightEnough ? bare : SyntaxFactory.ParenthesizedExpression(bare);
    }

    private sealed class TernaryTest(ExpressionSyntax subject, PatternSyntax? pattern, bool negated)
    {
        public ExpressionSyntax Subject { get; } = subject;

        public PatternSyntax? Pattern { get; } = pattern;

        public bool Negated { get; } = negated;

        public bool IsGuard { get; private set; }

        public static TernaryTest ForGuard(ExpressionSyntax condition) =>
            new(condition, null, false) { IsGuard = true };

        public static TernaryTest ForPattern(ExpressionSyntax subject, PatternSyntax pattern) =>
            new(subject, pattern, false);

        public static TernaryTest ForBoolean(ExpressionSyntax condition, bool negated) =>
            new(condition, null, negated);

        public ExpressionSyntax AsCondition()
        {
            if (Pattern is null)
                return Negated
                    ? SyntaxFactory.PrefixUnaryExpression(
                        SyntaxKind.LogicalNotExpression,
                        Governing(Subject)
                    )
                    : Subject;

            return SyntaxFactory.IsPatternExpression(Subject, Pattern);
        }
    }
}
