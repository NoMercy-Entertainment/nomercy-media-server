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

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using NoMercy.Analyzers;
using Xunit;

namespace NoMercy.Tests.Analyzers;

/// <summary>
/// The value of NT0001's fix is in the text it produces: a pattern switch where the
/// condition is a null, type, pattern or constant test, a boolean switch otherwise, and
/// one switch with every arm for a chain of ?:.
/// </summary>
public sealed class NoTernaryCodeFixProviderTests
{
    private static async Task VerifyFixAsync(
        string before,
        string after,
        int diagnostics,
        int incrementalIterations = 1,
        string? fixAllAfter = null
    )
    {
        CSharpCodeFixTest<NoTernaryAnalyzer, NoTernaryCodeFixProvider, DefaultVerifier> test = new()
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };

        for (int location = 0; location < diagnostics; location++)
        {
            test.ExpectedDiagnostics.Add(
                new DiagnosticResult(
                    DiagnosticIds.NoTernary,
                    DiagnosticSeverity.Error
                ).WithLocation(location)
            );
        }

        test.TestState.Sources.Add(("Consumer.cs", before));
        test.FixedState.Sources.Add(("Consumer.cs", after));
        if (fixAllAfter is not null)
            test.BatchFixedState.Sources.Add(("Consumer.cs", fixAllAfter));

        test.NumberOfFixAllIterations = 1;
        test.NumberOfIncrementalIterations = incrementalIterations;

        await test.RunAsync();
    }

    [Fact]
    public async Task BooleanCondition_BecomesTrueFalseSwitch()
    {
        string before = """
            public class Service
            {
                public string Go(bool flag) => {|#0:flag ? "a" : "b"|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(bool flag) => flag switch { true => "a", false => "b" };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task NegatedBoolean_SwapsTheArmsInsteadOfNegating()
    {
        string before = """
            public class Service
            {
                public string Go(bool flag) => {|#0:!flag ? "a" : "b"|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(bool flag) => flag switch { true => "b", false => "a" };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task CompoundCondition_IsParenthesizedAsTheSubject()
    {
        string before = """
            public class Service
            {
                public string Go(bool first, bool second) => {|#0:first && second ? "a" : "b"|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(bool first, bool second) => (first && second) switch { true => "a", false => "b" };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task NullComparison_BecomesNullPattern()
    {
        string before = """
            public class Service
            {
                public string Go(string? text) => {|#0:text == null ? "none" : text|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(string? text) => text switch { null => "none", _ => text };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task NotNullComparison_BecomesNotNullPattern()
    {
        string before = """
            public class Service
            {
                public int Go(string? text) => {|#0:text != null ? text.Length : 0|};
            }
            """;

        string after = """
            public class Service
            {
                public int Go(string? text) => text switch { not null => text.Length, _ => 0 };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task ConstantComparison_BecomesConstantPattern()
    {
        string before = """
            public class Service
            {
                private const int Limit = 10;

                public string Go(int value) => {|#0:value == Limit ? "full" : "room"|};
            }
            """;

        string after = """
            public class Service
            {
                private const int Limit = 10;

                public string Go(int value) => value switch { Limit => "full", _ => "room" };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task ComparisonOfTwoVariables_StaysBoolean()
    {
        string before = """
            public class Service
            {
                public string Go(int left, int right) => {|#0:left == right ? "same" : "different"|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(int left, int right) => (left == right) switch { true => "same", false => "different" };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task TypeTest_BecomesTypePattern()
    {
        string before = """
            public class Service
            {
                public string Go(object value) => {|#0:value is string ? "text" : "other"|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(object value) => value switch { string => "text", _ => "other" };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task DeclarationPattern_KeepsItsVariableForTheFirstArm()
    {
        string before = """
            public class Service
            {
                public int Go(object value) => {|#0:value is string text ? text.Length : 0|};
            }
            """;

        string after = """
            public class Service
            {
                public int Go(object value) => value switch { string text => text.Length, _ => 0 };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task ChainOnOneValue_BecomesOneSwitchWithEveryArm()
    {
        string before = """
            public class Service
            {
                public string Go(int value) =>
                    {|#0:value == 1 ? "one" : {|#1:value == 2 ? "two" : "many"|}|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(int value) =>
                    value switch
                    {
                        1 => "one",
                        2 => "two",
                        _ => "many"
                    };
            }
            """;

        await VerifyFixAsync(before, after, 2);
    }

    [Fact]
    public async Task ChainOnDifferentConditions_BecomesOneSwitchWithWhenArms()
    {
        string before = """
            public class Service
            {
                public string Go(bool first, bool second) =>
                    {|#0:first ? "first" : {|#1:second ? "second" : "none"|}|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(bool first, bool second) =>
                    true switch
                    {
                        _ when first => "first",
                        _ when second => "second",
                        _ => "none"
                    };
            }
            """;

        await VerifyFixAsync(before, after, 2);
    }

    [Fact]
    public async Task ConditionDeclaringAnOutVariable_UsesAWhenGuardSoTheVariableIsAssigned()
    {
        string before = """
            public class Service
            {
                public int Go(string text) => {|#0:text.Length > 0 && int.TryParse(text, out int number) ? number : 0|};
            }
            """;

        string after = """
            public class Service
            {
                public int Go(string text) => true switch { _ when text.Length > 0 && int.TryParse(text, out int number) => number, _ => 0 };
            }
            """;

        await VerifyFixAsync(before, after, 1);
    }

    [Fact]
    public async Task TernaryInsideAnArm_IsRewrittenToo()
    {
        string before = """
            public class Service
            {
                public string Go(bool outer, bool inner) =>
                    {|#0:outer ? ({|#1:inner ? "a" : "b"|}) : "c"|};
            }
            """;

        string after = """
            public class Service
            {
                public string Go(bool outer, bool inner) =>
                    outer switch
                    {
                        true => (inner switch { true => "a", false => "b" }),
                        false => "c"
                    };
            }
            """;

        string fixAllAfter = """
            public class Service
            {
                public string Go(bool outer, bool inner) =>
                    outer switch
                    {
                        true => (inner switch
                        {
                            true => "a",
                            false => "b"
                        }),
                        false => "c"
                    };
            }
            """;

        await VerifyFixAsync(before, after, 2, incrementalIterations: 2, fixAllAfter: fixAllAfter);
    }
}
