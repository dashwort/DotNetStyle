using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotNetStyle;

internal static class ClassRules
{
    internal static readonly DiagnosticDescriptor ClassSize = ReadabilityAnalyzer.Rule("AH014", "Split '{0}' by responsibility. It contains {1} code lines (maximum 300)");
    internal static readonly DiagnosticDescriptor Dependencies = ReadabilityAnalyzer.Rule("AH015", "Reduce the constructor dependencies of '{0}' (maximum seven)");
    internal static readonly DiagnosticDescriptor Partial = ReadabilityAnalyzer.Rule("AH016",
        "Keep '{0}' in one class. Only a generated companion requires partial");

    internal static void Check(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || type.IsImplicitlyDeclared)
        {
            return;
        }

        var declarations = type.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax(context.CancellationToken))
            .OfType<TypeDeclarationSyntax>().Where(declaration => !Generated(declaration)).ToArray();

        if (declarations.Length == 0)
        {
            return;
        }

        CheckPartial(context, type, declarations);

        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (options.TryGetValue("build_property.IsTestProject", out string? test) && bool.TryParse(test, out bool testing) && testing)
        {
            return;
        }

        int lines = declarations.Sum(CodeLines);
        if (lines > 300)
        {
            context.ReportDiagnostic(Diagnostic.Create(ClassSize, declarations[0].Identifier.GetLocation(), type.Name, lines));
        }

        foreach (var declaration in declarations)
        {
            CheckConstructors(context, declaration);
        }
    }

    private static void CheckPartial(SymbolAnalysisContext context, INamedTypeSymbol type, TypeDeclarationSyntax[] declarations)
    {
        bool generatedCompanion = declarations.Length == 1 && type.DeclaringSyntaxReferences.Length > 1;

        if (generatedCompanion)
        {
            return;
        }

        foreach (var declaration in declarations)
        {
            if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                context.ReportDiagnostic(Diagnostic.Create(Partial, declaration.Identifier.GetLocation(), type.Name));
            }
        }
    }

    private static bool Generated(TypeDeclarationSyntax declaration)
    {
        string name = declaration.SyntaxTree.FilePath;
        return name.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase);
    }

    private static int CodeLines(TypeDeclarationSyntax declaration)
    {
        var lines = new HashSet<int>();
        var text = declaration.SyntaxTree.GetText();
        foreach (var token in declaration.DescendantTokens())
        {
            if (token.Span.IsEmpty)
            {
                continue;
            }

            int start = text.Lines.GetLineFromPosition(token.SpanStart).LineNumber;
            int end = text.Lines.GetLineFromPosition(token.Span.End - 1).LineNumber;
            for (int index = start; index <= end; index++)
            {
                lines.Add(index);
            }
        }

        return lines.Count;
    }

    private static void CheckConstructors(SymbolAnalysisContext context, TypeDeclarationSyntax declaration)
    {
        if (declaration is ClassDeclarationSyntax && declaration.ParameterList?.Parameters.Count > 7)
        {
            context.ReportDiagnostic(Diagnostic.Create(Dependencies, declaration.Identifier.GetLocation(), declaration.Identifier.ValueText));
        }

        foreach (var constructor in declaration.Members.OfType<ConstructorDeclarationSyntax>())
        {
            if (constructor.ParameterList.Parameters.Count > 7)
            {
                context.ReportDiagnostic(Diagnostic.Create(Dependencies, constructor.Identifier.GetLocation(), constructor.Identifier.ValueText));
            }
        }
    }
}
