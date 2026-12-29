using System.Collections.Immutable;
using AgentHarness.Enforcement.Tests.Support;
using DotNetStyle;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis;
using Xunit;

namespace AgentHarness.Enforcement.Tests.Readability;

public class ReadabilityTests
{
    [Theory]
    [InlineData("class Sample { void M() { int x = 1; x++; } }", "AH010")]
    [InlineData("class Sample { void M() { if (true) return; } }", "AH011")]
    [InlineData("class Sample { int M() { return Get(); } }", "AH012")]
    [InlineData("class Sample { int M(int x) { return x + 1; } }", "AH012")]
    [InlineData("class Sample { int M() => Get(); }", "AH012")]
    public async Task ReportsStatementReadabilityViolations(string source, string rule)
    {
        Assert.Contains(await Analyze(source, "Application/Sample.cs"), diagnostic => diagnostic.Id == rule);
    }

    [Theory]
    [InlineData("#pragma warning disable AH003\nclass Sample {}")]
    [InlineData("#pragma warning disable AH003, IDE0055\nclass Sample {}")]
    [InlineData("#pragma warning disable AH004\nclass Sample {}")]
    [InlineData("#pragma warning disable AH010\nclass Sample {}")]
    [InlineData("#pragma warning disable AH011\nclass Sample {}")]
    [InlineData("#pragma warning disable AH012\nclass Sample {}")]
    [InlineData("#pragma warning disable IDE0011\nclass Sample {}")]
    [InlineData("#pragma warning disable IDE0055\nclass Sample {}")]
    public async Task RejectsPragmaDisablingBuildRules(string source)
    {
        Assert.Contains(await Analyze(source), diagnostic => diagnostic.Id == "AH013");
    }

    [Fact]
    public async Task AllowsPragmasForOtherRulesAndRestores()
    {
        const string source = "#pragma warning disable CS0168\n#pragma warning restore AH003\nclass Sample {}";

        Assert.DoesNotContain(await Analyze(source), diagnostic => diagnostic.Id == "AH013");
    }

    [Fact]
    public async Task CannotSuppressThePragmaRuleItself()
    {
        const string source = "#pragma warning disable AH013\n#pragma warning disable AH003\nclass Sample {}";

        Assert.Contains(await Analyze(source), diagnostic => diagnostic.Id == "AH013");
    }

    [Fact]
    public async Task AcceptsSeparatedStatementsAndNamedReturns()
    {
        const string source = """
            class Sample
            {
                int M(int x)
                {
                    if (x == 0)
                    {
                        return 0;
                    }

                    int result = x + 1;

                    return result;
                }
            }
            """;

        Assert.Empty(await Analyze(source, "Application/Sample.cs"));
    }

    [Theory]
    [InlineData("class Sample {} interface IExtra {}", "AH001")]
    [InlineData("class Wrong {}", "AH001")]
    [InlineData("class Sample { class Inner {} }", "AH001")]
    [InlineData("class Sample { bool M(bool a, bool b, bool c, bool d) => a && b && (c || d); }", "AH003")]
    [InlineData("class Sample { int M(bool a, bool b) => a ? b ? 1 : 2 : 3; }", "AH004")]
    [InlineData("class Sample { int M(bool a) => a ? M(false) : 1; }", "AH004")]
    [InlineData("class Sample { void M() { if (true) { while (true) { if (true) { if (true) return; } } } } }", "AH005")]
    [InlineData("class Sample { void M() {} void N() {} }", "AH006")]
    public async Task ReportsViolation(string source, string rule)
    {
        Assert.Contains(await Analyze(source), diagnostic => diagnostic.Id == rule);
    }

    [Theory]
    [InlineData(147, false)]
    [InlineData(148, true)]
    public async Task CountsPartialClassCodeTogether(int fields, bool violation)
    {
        string members = string.Join("\n", Enumerable.Range(0, fields).Select(i => $"int field{i};"));

        string source = $"partial class Sample\n{{\n{members}\n}}";

        var a = CSharpSyntaxTree.ParseText(source, path: "A/Sample.cs");

        var b = CSharpSyntaxTree.ParseText(source.Replace("field", "extra"), path: "B/Sample.cs");

        var diagnostics = await AnalyzeTrees("Product", a, b);

        Assert.Equal(violation, diagnostics.Any(d => d.Id == "AH014"));

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "AH016");
    }

    [Fact]
    public async Task RejectsUnnecessaryPartialClass()
    {
        var diagnostics = await Analyze("partial class Sample {}");

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "AH016");
    }

    [Fact]
    public async Task AllowsSingleHandwrittenPartWithGeneratedCompanion()
    {
        var manual = CSharpSyntaxTree.ParseText("partial class Sample {}", path: "Sample.cs");

        var generated = CSharpSyntaxTree.ParseText("partial class Sample {}", path: "Sample.g.cs");

        var diagnostics = await AnalyzeTrees("Product", manual, generated);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "AH016");
    }

    [Theory]
    [InlineData("record Sample { public Sample(A a,B b,C c,D d,E e,F f,G g,H h) {} }", true)]
    [InlineData("class Sample(A a,B b,C c,D d,E e,F f,G g,H h) {}", true)]
    [InlineData("class Sample { public Sample(A a,B b,C c,D d,E e,F f,G g,H h) {} }", true)]
    [InlineData("class Sample(A a,B b,C c,D d,E e,F f,G g) {}", false)]
    public async Task LimitsConstructorDependencies(string source, bool violation)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(violation, diagnostics.Any(d => d.Id == "AH015"));
    }

    [Fact]
    public async Task LimitsMethodLength()
    {
        string statements = string.Concat(Enumerable.Repeat("value++;\n", 31));

        Assert.Contains(await Analyze("class Sample { void M(int value) {\n" + statements + "} }"),
            diagnostic => diagnostic.Id == "AH002");
    }

    [Theory]
    [InlineData("class Sample { int M(bool flag) => flag; }", "Tools/Files/Sample.cs")]
    [InlineData("class Sample\n{\n    void M(bool a, bool b, bool c)\n    {\n        if (a && b && c)\n        {\n            return;\n        }\n    }\n}", "Tools/Files/Sample.cs")]
    [InlineData("class Generated {} class Other {}", "Sample.g.cs")]
    public async Task AcceptsReadableCode(string source, string file)
    {
        Assert.Empty(await Analyze(source, file));
    }

    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string file = "Sample.cs")
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: file);

        string assembly = "SampleProject";

        var diagnostics = await AnalyzeTrees(assembly, tree);

        return diagnostics;
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeTrees(string assembly, params SyntaxTree[] trees)
    {
        var compilation = CSharpCompilation.Create(assembly, trees,
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var analyzer = new ReadabilityAnalyzer();

        var analyzerOptions = new AnalyzerOptions([], new TestAnalyzerConfigOptionsProvider());

        var diagnostics = await compilation.WithAnalyzers([analyzer], analyzerOptions).GetAnalyzerDiagnosticsAsync();

        return diagnostics;
    }
}
