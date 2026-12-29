using Microsoft.CodeAnalysis.Diagnostics;

namespace AgentHarness.Enforcement.Tests.Support;

internal sealed class TestAnalyzerConfigOptions : AnalyzerConfigOptions
{
    private const string ProtectedRules = "AH003;AH004;AH010;AH011;AH012;IDE0011;IDE0055";

    public override bool TryGetValue(string key, out string value)
    {
        bool isProtectedRules = key == "build_property.DisallowedWarningSuppressions";

        if (isProtectedRules)
        {
            value = ProtectedRules;
        }
        else
        {
            value = string.Empty;
        }

        return isProtectedRules;
    }
}
