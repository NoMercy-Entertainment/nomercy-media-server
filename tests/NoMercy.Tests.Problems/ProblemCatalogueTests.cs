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

using Newtonsoft.Json.Linq;
using NoMercy.Problems;
using Xunit;

namespace NoMercy.Tests.Problems;

[Trait("Category", "Unit")]
public sealed class ProblemCatalogueTests
{
    private static readonly Dictionary<string, int> SeverityLevel = new()
    {
        ["info"] = 1,
        ["warning"] = 2,
        ["error"] = 3,
        ["fatal"] = 4,
    };

    private static JObject Source()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);

        while (
            folder is not null && !File.Exists(Path.Combine(folder.FullName, "NoMercy.Server.sln"))
        )
            folder = folder.Parent;

        return JObject.Parse(
            File.ReadAllText(
                Path.Combine(folder!.FullName, "src", "NoMercy.Problems", "problems.json")
            )
        );
    }

    private static List<string> CodeNames()
    {
        JObject source = Source();
        List<string> names = [];
        foreach (JToken family in source["families"]!)
        foreach (JToken code in family["codes"]!)
            names.Add($"{source["scope"]}:{family["name"]}/{code["name"]}");
        return names;
    }

    public static TheoryData<string> Codes() => new(CodeNames());

    private static (JObject Source, JToken Family, JToken Code) Entry(string code)
    {
        JObject source = Source();
        foreach (JToken family in source["families"]!)
        foreach (JToken entry in family["codes"]!)
            if ($"{source["scope"]}:{family["name"]}/{entry["name"]}" == code)
                return (source, family, entry);
        throw new KeyNotFoundException(code);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_code_of_the_json_is_generated_with_the_same_fields(string code)
    {
        (JObject source, JToken family, JToken entry) = Entry(code);
        int expectedId =
            source.Value<int>("vendor") * 100_000
            + SeverityLevel[entry.Value<string>("severity")!] * 10_000
            + family.Value<int>("category") * 100
            + entry.Value<int>("event");

        ProblemCode generated = ProblemCatalogue.All.Single(item => item.Code == code);

        generated.Id.Should().Be(expectedId);
        generated.Family.Should().Be(family.Value<string>("name"));
        ((int)generated.Severity).Should().Be(SeverityLevel[entry.Value<string>("severity")!]);
        generated.Status.Should().Be(entry.Value<int>("status"));
        generated.Title.Should().Be(entry.Value<string>("title"));
        generated.Suggestion.Should().Be(entry.Value<string>("suggestion"));
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void Every_code_answers_as_a_problem_with_its_status_id_severity_and_suggestion(
        string code
    )
    {
        ProblemCode entry = ProblemCatalogue.All.Single(item => item.Code == code);

        JObject body = ProblemAnswer.Body(new(entry, "what went wrong"), "/pages/home", "trace-1");

        body.Value<int>("status").Should().Be(entry.Status);
        body.Value<string>("title").Should().Be(entry.Title);
        body.Value<string>("detail").Should().Be("what went wrong");
        body.Value<string>("instance").Should().Be("/pages/home");
        body.Value<string>("traceId").Should().Be("trace-1");
        body.Value<string>("code").Should().Be(code);
        body.Value<int>("id").Should().Be(entry.Id);
        body.Value<string>("family").Should().Be(entry.Family);
        body.Value<string>("severity").Should().Be(entry.Severity.ToString().ToLowerInvariant());
        body.Value<string>("suggestion").Should().Be(entry.Suggestion);
    }

    [Fact]
    public void The_generated_catalogue_holds_exactly_the_codes_of_the_json()
    {
        ProblemCatalogue.All.Select(item => item.Code).Should().BeEquivalentTo(CodeNames());
    }

    [Fact]
    public void No_two_codes_share_a_numeric_id()
    {
        ProblemCatalogue.All.Select(item => item.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void A_context_goes_out_as_an_object_and_no_context_is_left_out()
    {
        Dictionary<string, string> context = new() { ["library"] = "01HZY0000000000000000000AB" };

        JObject with = ProblemAnswer.Body(
            new(ProblemCatalogue.Job.Busy, context: context),
            null,
            null
        );
        JObject without = ProblemAnswer.Body(new(ProblemCatalogue.Job.Busy), null, null);

        with["context"]!.Value<string>("library").Should().Be("01HZY0000000000000000000AB");
        without.ContainsKey("context").Should().BeFalse();
        without.ContainsKey("detail").Should().BeFalse();
    }
}
