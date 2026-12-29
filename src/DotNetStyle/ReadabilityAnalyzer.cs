using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotNetStyle;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReadabilityAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor FileLayout = Rule("AH001", "Declare only '{0}' in this file. Move '{1}' to its own matching file");
    private static readonly DiagnosticDescriptor MethodSize = Rule("AH002", "Extract a named step. This body has {0} code lines (maximum 30)");
    private static readonly DiagnosticDescriptor Condition = Rule("AH003", "Use at most three checks and extract mixed AND/OR logic into named predicates");
    private static readonly DiagnosticDescriptor Ternary = Rule("AH004", "Use an if block or a named method for this complex ternary");
    private static readonly DiagnosticDescriptor Nesting = Rule("AH005", "Use a guard clause or extract a method. Maximum nesting is three levels");
    private static readonly DiagnosticDescriptor Spacing = Rule("AH006", "Leave one blank line between members");
    private static readonly DiagnosticDescriptor StatementSpacing = Rule("AH010", "Leave exactly one blank line between statements");
    private static readonly DiagnosticDescriptor IfBraces = Rule("AH011", "Use a multi-line block with braces for each if and else body");
    private static readonly DiagnosticDescriptor NamedReturn = Rule("AH012", "Assign the return expression to a named variable before returning it");
    private static readonly DiagnosticDescriptor DisabledRule = new(
        "AH013",
        "Do not disable build rules",
        "Remove this pragma because it disables a build-enforced rule",
        "Readability",
        DiagnosticSeverity.Error,
        true,
        customTags: [WellKnownDiagnosticTags.NotConfigurable]);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [FileLayout, MethodSize, Condition, Ternary, Nesting, Spacing,
            StatementSpacing, IfBraces, NamedReturn, DisabledRule, ClassRules.ClassSize, ClassRules.Dependencies, ClassRules.Partial];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(ClassRules.Check, SymbolKind.NamedType);
        context.RegisterSyntaxNodeAction(CheckType, SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration,
            SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.RecordDeclaration,
            SyntaxKind.RecordStructDeclaration);
        context.RegisterSyntaxNodeAction(CheckBody, SyntaxKind.Block, SyntaxKind.ArrowExpressionClause);
        context.RegisterSyntaxNodeAction(CheckCondition, SyntaxKind.LogicalAndExpression,
            SyntaxKind.LogicalOrExpression, SyntaxKind.AndPattern, SyntaxKind.OrPattern);
        context.RegisterSyntaxNodeAction(CheckTernary, SyntaxKind.ConditionalExpression);
        context.RegisterSyntaxNodeAction(CheckStatementSpacing, SyntaxKind.Block, SyntaxKind.SwitchSection);
        context.RegisterSyntaxNodeAction(CheckIfBraces, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(CheckReturn, SyntaxKind.ReturnStatement);
        context.RegisterSyntaxNodeAction(CheckExpressionBody, SyntaxKind.ArrowExpressionClause);
        context.RegisterSyntaxTreeAction(CheckPragmaWarnings);
        context.RegisterSyntaxNodeAction(CheckDepth, SyntaxKind.IfStatement, SyntaxKind.ForStatement,
            SyntaxKind.ForEachStatement, SyntaxKind.ForEachVariableStatement, SyntaxKind.WhileStatement,
            SyntaxKind.DoStatement, SyntaxKind.SwitchStatement, SyntaxKind.TryStatement);
    }

    private static void CheckPragmaWarnings(SyntaxTreeAnalysisContext context)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        ImmutableHashSet<string> protectedRules = options.TryGetValue(
            "build_property.DisallowedWarningSuppressions", out var configuredRules)
            ? configuredRules.Split(';').Where(rule => rule.Length > 0)
                .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase)
            : ImmutableHashSet<string>.Empty.WithComparer(StringComparer.OrdinalIgnoreCase);

        var root = context.Tree.GetRoot(context.CancellationToken);
        foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
        {
            if (trivia.GetStructure() is not PragmaWarningDirectiveTriviaSyntax directive
                || !directive.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword))
            {
                continue;
            }

            bool disablesAll = directive.ErrorCodes.Count == 0;
            bool disablesProtectedRule = directive.ErrorCodes.Any(code => protectedRules.Contains(code.ToString()));
            if (disablesAll || disablesProtectedRule)
            {
                context.ReportDiagnostic(Diagnostic.Create(DisabledRule, directive.GetLocation()));
            }
        }
    }

    private static void CheckStatementSpacing(SyntaxNodeAnalysisContext context)
    {
        var statements = context.Node switch
        {
            BlockSyntax block => block.Statements,
            SwitchSectionSyntax section => section.Statements,
            _ => default
        };

        var lines = context.Node.SyntaxTree.GetText(context.CancellationToken).Lines;
        for (int index = 1; index < statements.Count; index++)
        {
            var previous = statements[index - 1];
            var current = statements[index];
            int previousLine = lines.GetLineFromPosition(previous.Span.End - 1).LineNumber;
            int currentLine = lines.GetLineFromPosition(current.SpanStart).LineNumber;
            int blankLines = 0;
            for (int line = previousLine + 1; line < currentLine; line++)
            {
                if (string.IsNullOrWhiteSpace(lines[line].ToString()))
                {
                    blankLines++;
                }
            }

            if (currentLine == previousLine || blankLines != 1)
            {
                context.ReportDiagnostic(Diagnostic.Create(StatementSpacing, current.GetFirstToken().GetLocation()));
            }
        }
    }

    private static void CheckIfBraces(SyntaxNodeAnalysisContext context)
    {
        var statement = (IfStatementSyntax)context.Node;
        if (!IsMultilineBlock(statement.Statement, statement.IfKeyword))
        {
            context.ReportDiagnostic(Diagnostic.Create(IfBraces, statement.IfKeyword.GetLocation()));
        }

        if (statement.Else is { Statement: not IfStatementSyntax } alternative
            && !IsMultilineBlock(alternative.Statement, alternative.ElseKeyword))
        {
            context.ReportDiagnostic(Diagnostic.Create(IfBraces, alternative.ElseKeyword.GetLocation()));
        }
    }

    private static bool IsMultilineBlock(StatementSyntax statement, SyntaxToken keyword)
    {
        if (statement is not BlockSyntax block)
        {
            return false;
        }

        var keywordLine = keyword.GetLocation().GetLineSpan().StartLinePosition.Line;
        var openLine = block.OpenBraceToken.GetLocation().GetLineSpan().StartLinePosition.Line;
        var closeLine = block.CloseBraceToken.GetLocation().GetLineSpan().StartLinePosition.Line;
        return openLine > keywordLine && closeLine > openLine;
    }

    private static void CheckReturn(SyntaxNodeAnalysisContext context)
    {
        var statement = (ReturnStatementSyntax)context.Node;
        if (statement.Expression != null && !IsNamedReturn(statement.Expression))
        {
            context.ReportDiagnostic(Diagnostic.Create(NamedReturn, statement.Expression.GetLocation()));
        }
    }

    private static bool IsNamedReturn(ExpressionSyntax expression)
    {
        if (expression is MemberAccessExpressionSyntax member)
        {
            return IsNamedReturn(member.Expression);
        }

        return expression is IdentifierNameSyntax or LiteralExpressionSyntax or ThisExpressionSyntax
            or DefaultExpressionSyntax;
    }

    private static void CheckExpressionBody(SyntaxNodeAnalysisContext context)
    {
        var arrow = (ArrowExpressionClauseSyntax)context.Node;
        if (arrow.Parent is not (MethodDeclarationSyntax or LocalFunctionStatementSyntax))
        {
            return;
        }

        var method = context.SemanticModel.GetDeclaredSymbol(arrow.Parent, context.CancellationToken) as IMethodSymbol;
        if (method == null || method.ReturnsVoid || IsNamedReturn(arrow.Expression))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(NamedReturn, arrow.Expression.GetLocation()));
    }

    internal static DiagnosticDescriptor Rule(string id, string message)
    {
        return new DiagnosticDescriptor(id, message, message, "Readability", DiagnosticSeverity.Error, true);
    }

    private static void CheckType(SyntaxNodeAnalysisContext context)
    {
        var type = (BaseTypeDeclarationSyntax)context.Node;
        string file = Path.GetFileNameWithoutExtension(type.SyntaxTree.FilePath);
        string name = type.Identifier.ValueText;

        if (name != file || type.Parent is TypeDeclarationSyntax)
        {
            context.ReportDiagnostic(Diagnostic.Create(FileLayout, type.Identifier.GetLocation(), file, name));
        }

        if (type is TypeDeclarationSyntax declaration)
        {
            CheckSpacing(context, declaration.Members);
        }
    }

    private static void CheckSpacing(SyntaxNodeAnalysisContext context, SyntaxList<MemberDeclarationSyntax> members)
    {
        for (int index = 1; index < members.Count; index++)
        {
            var previous = members[index - 1];
            var current = members[index];
            if (previous is not BaseMethodDeclarationSyntax && current is not BaseMethodDeclarationSyntax)
            {
                continue;
            }

            int end = previous.GetLocation().GetLineSpan().EndLinePosition.Line;
            var first = current.GetLeadingTrivia().FirstOrDefault(item => !item.IsKind(SyntaxKind.WhitespaceTrivia)
                && !item.IsKind(SyntaxKind.EndOfLineTrivia));
            var start = first.RawKind == 0 ? current.GetLocation() : first.GetLocation();
            if (start.GetLineSpan().StartLinePosition.Line != end + 2)
            {
                context.ReportDiagnostic(Diagnostic.Create(Spacing, current.GetFirstToken().GetLocation()));
            }
        }
    }

    private static void CheckBody(SyntaxNodeAnalysisContext context)
    {
        var body = context.Node;
        if (body.Parent is not (BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax
            or AnonymousFunctionExpressionSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax))
        {
            return;
        }

        var span = body.GetLocation().GetLineSpan();
        if (span.EndLinePosition.Line - span.StartLinePosition.Line < 30)
        {
            return;
        }

        var lines = new HashSet<int>();
        foreach (var token in body.DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.OpenBraceToken) && !token.IsKind(SyntaxKind.CloseBraceToken))
            {
                lines.Add(token.GetLocation().GetLineSpan().StartLinePosition.Line);
            }
        }

        if (lines.Count > 30)
        {
            context.ReportDiagnostic(Diagnostic.Create(MethodSize, body.Parent.GetFirstToken().GetLocation(), lines.Count));
        }
    }

    private static void CheckCondition(SyntaxNodeAnalysisContext context)
    {
        var node = context.Node;
        if (node.Ancestors().TakeWhile(IsGrouping).Any(IsBooleanOperator))
        {
            return;
        }

        var operators = node.DescendantNodesAndSelf(IsGrouping).Where(IsBooleanOperator).ToArray();
        bool hasAnd = operators.Any(item => item.IsKind(SyntaxKind.LogicalAndExpression) || item.IsKind(SyntaxKind.AndPattern));
        bool hasOr = operators.Any(item => item.IsKind(SyntaxKind.LogicalOrExpression) || item.IsKind(SyntaxKind.OrPattern));
        bool mixesOperators = hasAnd && hasOr;
        if (operators.Length >= 3 || mixesOperators)
        {
            context.ReportDiagnostic(Diagnostic.Create(Condition, node.GetLocation()));
        }
    }

    private static bool IsGrouping(SyntaxNode node)
    {
        return IsBooleanOperator(node) || node is ParenthesizedExpressionSyntax or ParenthesizedPatternSyntax
            or PrefixUnaryExpressionSyntax or IsPatternExpressionSyntax or UnaryPatternSyntax;
    }

    private static bool IsBooleanOperator(SyntaxNode node)
    {
        return node.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression
            or SyntaxKind.AndPattern or SyntaxKind.OrPattern;
    }

    private static void CheckTernary(SyntaxNodeAnalysisContext context)
    {
        var expression = (ConditionalExpressionSyntax)context.Node;
        if (!SimpleTest(expression.Condition) || !SimpleValue(expression.WhenTrue) || !SimpleValue(expression.WhenFalse))
        {
            context.ReportDiagnostic(Diagnostic.Create(Ternary, expression.QuestionToken.GetLocation()));
        }
    }

    private static bool SimpleTest(ExpressionSyntax test)
    {
        if (test is BinaryExpressionSyntax comparison && comparison.Kind() is SyntaxKind.EqualsExpression
            or SyntaxKind.NotEqualsExpression or SyntaxKind.LessThanExpression or SyntaxKind.GreaterThanExpression
            or SyntaxKind.LessThanOrEqualExpression or SyntaxKind.GreaterThanOrEqualExpression)
        {
            return SimpleValue(comparison.Left) && SimpleValue(comparison.Right);
        }

        if (test is PrefixUnaryExpressionSyntax prefix && prefix.IsKind(SyntaxKind.LogicalNotExpression))
        {
            return SimpleValue(prefix.Operand);
        }

        return SimpleValue(test);
    }

    private static bool SimpleValue(ExpressionSyntax value)
    {
        if (value is MemberAccessExpressionSyntax access)
        {
            return SimpleValue(access.Expression);
        }

        return value is IdentifierNameSyntax or LiteralExpressionSyntax or ThisExpressionSyntax;
    }

    private static void CheckDepth(SyntaxNodeAnalysisContext context)
    {
        int depth = 0;
        foreach (var node in context.Node.AncestorsAndSelf())
        {
            if (node is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                break;
            }

            if (node is IfStatementSyntax && node.Parent is ElseClauseSyntax)
            {
                continue;
            }

            if (node is IfStatementSyntax or WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax
                or CommonForEachStatementSyntax or SwitchStatementSyntax or TryStatementSyntax)
            {
                depth++;
            }
        }

        if (depth > 3)
        {
            context.ReportDiagnostic(Diagnostic.Create(Nesting, context.Node.GetFirstToken().GetLocation()));
        }
    }

}
