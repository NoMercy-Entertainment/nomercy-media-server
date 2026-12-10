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
/// NT0001 reports the ?: operator and nothing that merely looks like it: ?. and ??
/// and nullable types are different syntax. Ternaries that cannot become a switch
/// (expression trees, generated code, migrations) stay unreported.
/// </summary>
public sealed class NoTernaryAnalyzerTests
{
    private static CSharpAnalyzerTest<NoTernaryAnalyzer, DefaultVerifier> CreateTest(
        string source,
        string fileName = "Consumer.cs"
    )
    {
        CSharpAnalyzerTest<NoTernaryAnalyzer, DefaultVerifier> test = new()
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add((fileName, source));

        return test;
    }

    private static DiagnosticResult Expected(int location) =>
        new DiagnosticResult(DiagnosticIds.NoTernary, DiagnosticSeverity.Warning).WithLocation(
            location
        );

    [Fact]
    public async Task Ternary_IsReported()
    {
        string source = """
            public class Service
            {
                public string Go(bool flag) => {|#0:flag ? "a" : "b"|};
            }
            """;

        CSharpAnalyzerTest<NoTernaryAnalyzer, DefaultVerifier> test = CreateTest(source);
        test.ExpectedDiagnostics.Add(Expected(0));

        await test.RunAsync();
    }

    [Fact]
    public async Task NestedTernary_ReportsEveryOperator()
    {
        string source = """
            public class Service
            {
                public string Go(int value) =>
                    {|#0:value == 1 ? "one" : {|#1:value == 2 ? "two" : "many"|}|};
            }
            """;

        CSharpAnalyzerTest<NoTernaryAnalyzer, DefaultVerifier> test = CreateTest(source);
        test.ExpectedDiagnostics.Add(Expected(0));
        test.ExpectedDiagnostics.Add(Expected(1));

        await test.RunAsync();
    }

    [Fact]
    public async Task NullConditionalCoalesceAndNullableTypes_AreNotReported()
    {
        string source = """
            public class Service
            {
                public int? Length(string? text) => text?.Length;

                public string Name(string? text) => text ?? "none";

                public int Count(int? value) => value.GetValueOrDefault();
            }
            """;

        await CreateTest(source).RunAsync();
    }

    [Fact]
    public async Task TernaryInsideAnExpressionTree_IsNotReported()
    {
        string source = """
            using System;
            using System.Linq;
            using System.Linq.Expressions;

            public class Service
            {
                public Expression<Func<int, string>> Label() => value => value > 0 ? "up" : "down";

                public IQueryable<string> Project(IQueryable<int> values) =>
                    values.Select(value => value > 0 ? "up" : "down");

                public string Inline(int[] values) =>
                    values.Select(value => {|#0:value > 0 ? "up" : "down"|}).First();
            }
            """;

        CSharpAnalyzerTest<NoTernaryAnalyzer, DefaultVerifier> test = CreateTest(source);
        test.ExpectedDiagnostics.Add(Expected(0));

        await test.RunAsync();
    }

    [Theory]
    [InlineData("src/NoMercy.Database/Migrations/20250101000000_Init.cs")]
    [InlineData("/repo/src/NoMercy.Database/Migrations/20250101000000_Init.Designer.cs")]
    [InlineData("Consumer.g.cs")]
    [InlineData("Consumer.Designer.cs")]
    public async Task TernaryInMigrationOrGeneratedFile_IsNotReported(string fileName)
    {
        string source = """
            public class Generated
            {
                public string Go(bool flag) => flag ? "a" : "b";
            }
            """;

        await CreateTest(source, fileName).RunAsync();
    }
}
