/*--------------------------------------------------------------------------------------------
 *  Copyright (c) Microsoft Corporation. All rights reserved.
 *  Licensed under the MIT License. See LICENSE in the project root for license information.
 *-------------------------------------------------------------------------------------------*/

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Unity.Analyzers.Resources;

namespace Microsoft.Unity.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class FileWithNullableAnalyzer : DiagnosticAnalyzer
{
	private const string RuleId = "UNT0040";

	internal static readonly DiagnosticDescriptor Rule = new(
		id: RuleId,
		title: Strings.FileWithNullableDiagnosticTitle,
		messageFormat: Strings.FileWithNullableDiagnosticMessageFormat,
		category: DiagnosticCategory.Correctness,
		defaultSeverity: DiagnosticSeverity.Info,
		isEnabledByDefault: true,
		helpLinkUri: HelpLink.ForDiagnosticId(RuleId),
		description: Strings.FileWithNullableDiagnosticDescription);

	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

	public override void Initialize(AnalysisContext context)
	{
		context.EnableConcurrentExecution();
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
		context.RegisterSyntaxNodeAction(AnalyzeSyntaxClassDeclaration, SyntaxKind.ClassDeclaration);
	}

	private void AnalyzeSyntaxClassDeclaration(SyntaxNodeAnalysisContext  context)
	{
		var classDecl = (ClassDeclarationSyntax)context.Node;
		if (classDecl == null || classDecl.BaseList == null)
			return;

		bool bExtendsMono = false;
		foreach (var baseType in classDecl.BaseList.Types)
		{
			var typeInfo = context.SemanticModel.GetTypeInfo(baseType.Type, context.CancellationToken);
			if (typeInfo.Type.Extends(typeof(UnityEngine.MonoBehaviour)))
			{
				bExtendsMono = true;
			}
		}

		if (!bExtendsMono)
			return;
		
		var root = classDecl.SyntaxTree.GetRoot(context.CancellationToken);
		var firstToken = root.GetFirstToken(false);
		var leadingTrivia = firstToken.LeadingTrivia;
		var nullableTrivia = leadingTrivia.FirstOrDefault(t => t.IsKind(SyntaxKind.NullableDirectiveTrivia));

		if (nullableTrivia == default)
		{
			// 没有任何 #nullable 指令 → 报告
			context.ReportDiagnostic(Diagnostic.Create(
				Rule, firstToken.GetLocation()));
			return;
		}
		
		if (!nullableTrivia.ToString().Trim().Equals("#nullable enable"))
		{
			context.ReportDiagnostic(Diagnostic.Create(Rule,nullableTrivia.GetLocation()));
		}
		
		//restore
		var lastToken = root.GetLastToken(includeZeroWidth: true);
		leadingTrivia = lastToken.LeadingTrivia;
		nullableTrivia = leadingTrivia.FirstOrDefault(t => t.IsKind(SyntaxKind.NullableDirectiveTrivia));
		
		if (nullableTrivia == default)
		{
			// 没有任何 #nullable 指令 → 报告
			context.ReportDiagnostic(Diagnostic.Create(
				Rule, lastToken.GetLocation()));
			return;
		}
		
		if (!nullableTrivia.ToString().Trim().Equals("#nullable restore"))
		{
			context.ReportDiagnostic(Diagnostic.Create(Rule,nullableTrivia.GetLocation()));
		}
	}
}

[ExportCodeFixProvider(LanguageNames.CSharp)]
public class FileWithNullableCodeFix : CodeFixProvider
{
	public sealed override ImmutableArray<string> FixableDiagnosticIds =>ImmutableArray.Create(FileWithNullableAnalyzer.Rule.Id);

	public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

	public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
		if (root == null)
			return;
		var diagnostic = context.Diagnostics.First();
		var diagnosticSpan = diagnostic.Location.SourceSpan;
		context.RegisterCodeFix(CodeAction.Create(Strings.FileWithNullableCodeFixTitle,
			ct =>AddNullableDirectiveAsync(context.Document, root, ct)
			,FixableDiagnosticIds.Single()),diagnostic);
	}
private async Task<Document> AddNullableDirectiveAsync(Document document, SyntaxNode root, CancellationToken ct)
{
    var newRoot = root;

    // --- Part 1: Handle #nullable enable at the top (Revised Logic) ---
    var firstToken = newRoot.GetFirstToken();
    var hasEnable = firstToken.LeadingTrivia.Any(t =>
        t.IsKind(SyntaxKind.NullableDirectiveTrivia) &&
        t.ToString().Contains("enable"));

    if (!hasEnable)
    {
        var enableDirective = SyntaxFactory.Trivia(
            SyntaxFactory.NullableDirectiveTrivia(SyntaxFactory.Token(SyntaxKind.EnableKeyword), true));
        
        // Create a new list for the leading trivia
        var newLeadingTrivia = new List<SyntaxTrivia>
        {
            enableDirective,
            SyntaxFactory.CarriageReturnLineFeed
        };

        // Add any existing trivia that isn't whitespace or a newline (e.g., file header comments)
        newLeadingTrivia.AddRange(firstToken.LeadingTrivia.Where(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia)));

        // Replace the first token with a new one containing the corrected trivia
        var newFirstToken = firstToken.WithLeadingTrivia(newLeadingTrivia);
        newRoot = newRoot.ReplaceToken(firstToken, newFirstToken);
    }

    // --- Part 2: Handle #nullable restore at the bottom ---
    var lastToken = newRoot.GetLastToken();
    var hasRestore = lastToken.TrailingTrivia.Any(t =>
        t.IsKind(SyntaxKind.NullableDirectiveTrivia) &&
        t.ToString().Contains("restore"));

    if (!hasRestore)
    {
        var restoreDirective = SyntaxFactory.Trivia(
            SyntaxFactory.NullableDirectiveTrivia(SyntaxFactory.Token(SyntaxKind.RestoreKeyword), true));

        var newTrailingTrivia = new List<SyntaxTrivia>();
        
        // Preserve existing non-whitespace trivia like comments
        newTrailingTrivia.AddRange(lastToken.TrailingTrivia.Where(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia)));

        if (newTrailingTrivia.Count > 0 && lastToken.TrailingTrivia.Count != 0)
        {
            newTrailingTrivia.Add(SyntaxFactory.CarriageReturnLineFeed);
        }

        newTrailingTrivia.Add(restoreDirective);
        newTrailingTrivia.Add(SyntaxFactory.CarriageReturnLineFeed);

        var newLastToken = lastToken.WithTrailingTrivia(newTrailingTrivia);
        newRoot = newRoot.ReplaceToken(lastToken, newLastToken);
    }

    return document.WithSyntaxRoot(newRoot);
}
	private async Task<Document> AddNullableDirectiveAsync2(Document document, SyntaxNode root, CancellationToken ct)
	{
		var newRoot = root;
		var firstToken = root.GetFirstToken();
		var hasEnable = firstToken.LeadingTrivia.Any(t =>
			t.IsKind(SyntaxKind.NullableDirectiveTrivia) &&
			t.ToString().Contains("enable"));

		if (!hasEnable)
		{
			var nullableDirective = SyntaxFactory.Trivia(SyntaxFactory.NullableDirectiveTrivia(SyntaxFactory.Token(SyntaxKind.EnableKeyword), true));
			newRoot = root.WithLeadingTrivia(
				new[] { nullableDirective }.Concat(root.GetLeadingTrivia()));
			//Console.WriteLine(nullableDirective.ToFullString());
		}
		
		// --- 尾部 ---
		var lastToken = newRoot.GetLastToken(includeZeroWidth: true);
		var hasRestore = lastToken.TrailingTrivia.Any(t =>
			t.IsKind(SyntaxKind.NullableDirectiveTrivia) &&
			t.ToString().Contains("restore"));

		if (!hasRestore)
		{
			/*
			var restoreDirective = SyntaxFactory.Trivia(
				SyntaxFactory.NullableDirectiveTrivia(SyntaxFactory.Token(SyntaxKind.RestoreKeyword), isActive: true));

			newRoot = newRoot.WithTrailingTrivia(newRoot.GetTrailingTrivia().Add(SyntaxFactory.CarriageReturnLineFeed).Add(restoreDirective));
			*/

			// 1. Create the '#nullable restore' directive trivia.
			var restoreDirective = SyntaxFactory.Trivia(
				SyntaxFactory.NullableDirectiveTrivia(SyntaxFactory.Token(SyntaxKind.RestoreKeyword), isActive: true));

			// 2. Get the last token's existing trailing trivia and add a newline and the new directive.
			var newTrailingTrivia = lastToken.TrailingTrivia
				.Add(SyntaxFactory.CarriageReturnLineFeed)
				.Add(restoreDirective);

			// 3. Create a new token with the updated trailing trivia.
			var newLastToken = lastToken.WithTrailingTrivia(newTrailingTrivia);

			// 4. Replace the old token with the new one in the syntax tree.
			newRoot = newRoot.ReplaceToken(lastToken, newLastToken);
		}
		
		return document.WithSyntaxRoot(newRoot);
	}
}
