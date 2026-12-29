using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis;

namespace AgentHarness.Enforcement.Tests.Support;

internal sealed class TestAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
{
    private readonly AnalyzerConfigOptions _options = new TestAnalyzerConfigOptions();

    public override AnalyzerConfigOptions GlobalOptions
    {
        get
        {
            var currentOptions = _options;

            return currentOptions;
        }
    }

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
    {
        var currentOptions = _options;

        return currentOptions;
    }

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
    {
        var currentOptions = _options;

        return currentOptions;
    }
}
