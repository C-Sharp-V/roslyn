// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Test.Utilities;
using Roslyn.Test.Utilities;
using Xunit;
using Xunit.Abstractions;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: parsing of the implies operator, as described in C-Sharp-V/Doc/ImpliesOperator-Specification.md.
    /// </summary>
    public class ImpliesOperatorParsingTests : ParsingTests
    {
        public ImpliesOperatorParsingTests(ITestOutputHelper output) : base(output)
        {
        }

        /// <summary>
        /// Parses an expression that has no syntax error, and describes its structure, with parentheses around each binary and
        /// conditional expression.
        /// </summary>
        private static string ParseAndDescribe(string text)
        {
            var expression = SyntaxFactory.ParseExpression(text);
            Assert.Equal(text, expression.ToFullString());
            Assert.Empty(expression.GetDiagnostics());
            return Describe(expression);
        }

        private static string Describe(ExpressionSyntax expression)
        {
            return expression switch
            {
                BinaryExpressionSyntax binary => $"({Describe(binary.Left)} {binary.OperatorToken.Text} {Describe(binary.Right)})",
                ConditionalExpressionSyntax conditional => $"({Describe(conditional.Condition)} ? {Describe(conditional.WhenTrue)} : {Describe(conditional.WhenFalse)})",
                _ => expression.ToString(),
            };
        }

        /// <summary>
        /// Describes each token whose text is implies or @implies, with its parent, as in "ImpliesKeyword&lt;ImpliesExpression".
        /// </summary>
        private static string DescribeImpliesTokens(SyntaxNode node)
        {
            var tokens = node.DescendantTokens().Where(t => t.Text is "implies" or "@implies");
            return string.Join(" | ", tokens.Select(t => $"{t.Kind()}<{t.Parent.Kind()}"));
        }

        private static string ParseExpressionAndDescribeImpliesTokens(string text)
        {
            var expression = SyntaxFactory.ParseExpression(text);
            Assert.Equal(text, expression.ToFullString());
            Assert.Empty(expression.GetDiagnostics());
            return DescribeImpliesTokens(expression);
        }

        private static string ParseStatementAndDescribeImpliesTokens(string text)
        {
            var statement = SyntaxFactory.ParseStatement(text);
            Assert.Equal(text, statement.ToFullString());
            Assert.Empty(statement.GetDiagnostics());
            return DescribeImpliesTokens(statement);
        }

        [Fact]
        public void SimpleImplies()
        {
            UsingNode("a implies b", SyntaxFactory.ParseExpression("a implies b"));

            N(SyntaxKind.ImpliesExpression);
            {
                N(SyntaxKind.IdentifierName);
                {
                    N(SyntaxKind.IdentifierToken, "a");
                }
                N(SyntaxKind.ImpliesKeyword);
                N(SyntaxKind.IdentifierName);
                {
                    N(SyntaxKind.IdentifierToken, "b");
                }
            }
            EOF();
        }

        [Theory]
        [InlineData("a implies b implies c", "(a implies (b implies c))")]
        [InlineData("a || b implies c && d", "((a || b) implies (c && d))")]
        [InlineData("a implies b || c", "(a implies (b || c))")]
        [InlineData("x?.IsValid ?? false implies y", "((x?.IsValid ?? false) implies y)")]
        [InlineData("y implies x?.IsValid ?? false", "(y implies (x?.IsValid ?? false))")]
        [InlineData("a implies b ? x : y", "((a implies b) ? x : y)")]
        [InlineData("c ? a implies b : d implies e", "(c ? (a implies b) : (d implies e))")]
        [InlineData("a == b implies c != d", "((a == b) implies (c != d))")]
        [InlineData("x is string implies y", "((x is string) implies y)")]
        [InlineData("!a implies b", "(!a implies b)")]
        public void Precedence(string text, string expected)
        {
            Assert.Equal(expected, ParseAndDescribe(text));
        }

        [Fact]
        public void Assignment()
        {
            var statement = (ExpressionStatementSyntax)SyntaxFactory.ParseStatement("x = a implies b;");
            Assert.Empty(statement.GetDiagnostics());

            var assignment = Assert.IsType<AssignmentExpressionSyntax>(statement.Expression);
            Assert.Equal(SyntaxKind.ImpliesExpression, assignment.Right.Kind());
        }

        [Fact]
        public void Lambda()
        {
            var lambda = Assert.IsType<SimpleLambdaExpressionSyntax>(SyntaxFactory.ParseExpression("x => x implies y"));
            Assert.Equal(SyntaxKind.ImpliesExpression, lambda.ExpressionBody.Kind());
        }

        [Theory]
        [InlineData("implies implies implies", "IdentifierToken<IdentifierName | ImpliesKeyword<ImpliesExpression | IdentifierToken<IdentifierName")]
        [InlineData("@implies implies b", "IdentifierToken<IdentifierName | ImpliesKeyword<ImpliesExpression")]
        [InlineData("a implies @implies", "ImpliesKeyword<ImpliesExpression | IdentifierToken<IdentifierName")]
        [InlineData("x.implies", "IdentifierToken<IdentifierName")]
        [InlineData("implies(x)", "IdentifierToken<IdentifierName")]
        [InlineData("M(implies: x)", "IdentifierToken<IdentifierName")]
        [InlineData("nameof(implies)", "IdentifierToken<IdentifierName")]
        [InlineData("implies => implies", "IdentifierToken<Parameter | IdentifierToken<IdentifierName")]
        [InlineData("new { implies = 1 }", "IdentifierToken<IdentifierName")]
        [InlineData("typeof(implies)", "IdentifierToken<IdentifierName")]
        [InlineData("$\"{a implies b}\"", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("x is > 0 implies y", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("x is T Implies", "")]
        public void ExpressionPositions(string text, string expected)
        {
            Assert.Equal(expected, ParseExpressionAndDescribeImpliesTokens(text));
        }

        [Theory]
        [InlineData("x is T implies y", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("x is T implies (y)", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("x is T implies !y", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("x is T implies", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies && y", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies & y", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies == y", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies ? a : b", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies is bool", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies and int z", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is T implies or U", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is { } implies && y", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x is { } implies y", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("x switch { T implies => 1 }", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("x switch { T implies when implies.Length > 0 => 1 }", "IdentifierToken<SingleVariableDesignation | IdentifierToken<IdentifierName")]
        public void PatternDesignations(string text, string expected)
        {
            Assert.Equal(expected, ParseExpressionAndDescribeImpliesTokens(text));
        }

        [Theory]
        [InlineData("(a) implies b", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("(A.B) implies c", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("(T)implies", "IdentifierToken<IdentifierName")]
        [InlineData("(T)implies - b", "IdentifierToken<IdentifierName")]
        [InlineData("(T)implies + b", "IdentifierToken<IdentifierName")]
        [InlineData("M((T)implies, b)", "IdentifierToken<IdentifierName")]
        public void Casts(string text, string expected)
        {
            Assert.Equal(expected, ParseExpressionAndDescribeImpliesTokens(text));
        }

        [Theory]
        [InlineData("M(out T implies)", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("M(out var implies, b)", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("(a implies b, c)", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("from implies in list select implies", "IdentifierToken<FromClause | IdentifierToken<IdentifierName")]
        [InlineData("from x in list where x is T implies select x", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("from x in list where x implies y select x", "ImpliesKeyword<ImpliesExpression")]
        public void DeclarationExpressions(string text, string expected)
        {
            Assert.Equal(expected, ParseExpressionAndDescribeImpliesTokens(text));
        }

        [Theory]
        [InlineData("switch (x) { case string implies when implies.Length > 0: break; }", "IdentifierToken<SingleVariableDesignation | IdentifierToken<IdentifierName")]
        [InlineData("switch (x) { case string implies: break; }", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("(string implies, int n) = t;", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("var (a, implies) = t;", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("foreach (string implies in list) { }", "IdentifierToken<ForEachStatement")]
        [InlineData("T implies = x;", "IdentifierToken<VariableDeclarator")]
        [InlineData("implies x = y;", "IdentifierToken<IdentifierName")]
        [InlineData("var implies = a implies b;", "IdentifierToken<VariableDeclarator | ImpliesKeyword<ImpliesExpression")]
        [InlineData("using (T implies = x) { }", "IdentifierToken<VariableDeclarator")]
        [InlineData("for (T implies = x; implies; ) { }", "IdentifierToken<VariableDeclarator | IdentifierToken<IdentifierName")]
        [InlineData("implies: x = y;", "IdentifierToken<LabeledStatement")]
        [InlineData("[A] implies b;", "IdentifierToken<IdentifierName")]
        [InlineData("return a implies b;", "ImpliesKeyword<ImpliesExpression")]
        [InlineData("if (x is string s implies s.Length > 0) { }", "ImpliesKeyword<ImpliesExpression")]
        public void Statements(string text, string expected)
        {
            Assert.Equal(expected, ParseStatementAndDescribeImpliesTokens(text));
        }

        [Fact]
        public void PatternCombinator()
        {
            // implies is not a pattern combinator: `x is > 0 implies < 10` is a syntax error.
            UsingNode("x is > 0 implies < 10", SyntaxFactory.ParseExpression("x is > 0 implies < 10"),
                // (1,18): error CS1525: Invalid expression term '<'
                // x is > 0 implies < 10
                Diagnostic(ErrorCode.ERR_InvalidExprTerm, "<").WithArguments("<").WithLocation(1, 18));

            N(SyntaxKind.ImpliesExpression);
            {
                N(SyntaxKind.IsPatternExpression);
                {
                    N(SyntaxKind.IdentifierName);
                    {
                        N(SyntaxKind.IdentifierToken, "x");
                    }
                    N(SyntaxKind.IsKeyword);
                    N(SyntaxKind.RelationalPattern);
                    {
                        N(SyntaxKind.GreaterThanToken);
                        N(SyntaxKind.NumericLiteralExpression);
                        {
                            N(SyntaxKind.NumericLiteralToken, "0");
                        }
                    }
                }
                N(SyntaxKind.ImpliesKeyword);
                N(SyntaxKind.LessThanExpression);
                {
                    M(SyntaxKind.IdentifierName);
                    {
                        M(SyntaxKind.IdentifierToken);
                    }
                    N(SyntaxKind.LessThanToken);
                    N(SyntaxKind.NumericLiteralExpression);
                    {
                        N(SyntaxKind.NumericLiteralToken, "10");
                    }
                }
            }
            EOF();
        }

        [Theory]
        [InlineData("a implies")]
        [InlineData("a implies= b")]
        public void SyntaxErrors(string text)
        {
            Assert.NotEmpty(SyntaxFactory.ParseExpression(text).GetDiagnostics());
        }

        [Fact]
        public void ThrowExpression()
        {
            // The parser accepts a throw expression as an operand, and the binder reports it (CS8115).
            var expression = SyntaxFactory.ParseExpression("a implies throw e");
            Assert.Empty(expression.GetDiagnostics());
            Assert.Equal(SyntaxKind.ThrowExpression, ((BinaryExpressionSyntax)expression).Right.Kind());
        }

        [Fact]
        public void PreprocessorDirectives()
        {
            // The parser of directives does not know the operator.
            var tree = SyntaxFactory.ParseSyntaxTree("""
                #if A implies B
                #endif
                """);
            tree.GetDiagnostics().Verify(
                // (1,7): error CS1025: Single-line comment or end-of-line expected
                // #if A implies B
                Diagnostic(ErrorCode.ERR_EndOfPPLineExpected, "implies").WithLocation(1, 7));

            tree = SyntaxFactory.ParseSyntaxTree("""
                #if implies
                #endif
                """);
            tree.GetDiagnostics().Verify();
        }

        [Fact]
        public void IdentifierInRegularCode()
        {
            var token = SyntaxFactory.ParseExpression("implies + 1").DescendantTokens().First();

            Assert.Equal(SyntaxKind.IdentifierToken, token.Kind());
            Assert.Equal(SyntaxKind.IdentifierToken, token.ContextualKind());
        }

        [Fact]
        public void NotInContextualKeywordTable()
        {
            Assert.Equal(SyntaxKind.None, SyntaxFacts.GetContextualKeywordKind("implies"));
            Assert.Equal(SyntaxKind.None, SyntaxFacts.GetKeywordKind("implies"));
        }

        [Fact]
        public void KeywordKindFacts()
        {
            Assert.Equal("implies", SyntaxFacts.GetText(SyntaxKind.ImpliesKeyword));
            Assert.True(SyntaxFacts.IsContextualKeyword(SyntaxKind.ImpliesKeyword));
            Assert.True(SyntaxFacts.IsKeywordKind(SyntaxKind.ImpliesKeyword));
            Assert.False(SyntaxFacts.IsReservedKeyword(SyntaxKind.ImpliesKeyword));
            Assert.Contains(SyntaxKind.ImpliesKeyword, SyntaxFacts.GetContextualKeywordKinds());
            Assert.Equal(SyntaxKind.ImpliesExpression, SyntaxFacts.GetBinaryExpression(SyntaxKind.ImpliesKeyword));
        }

        [Fact]
        public void SyntaxFactoryNode()
        {
            var node = SyntaxFactory.BinaryExpression(SyntaxKind.ImpliesExpression, SyntaxFactory.IdentifierName("a"), SyntaxFactory.IdentifierName("b"));

            Assert.Equal(SyntaxKind.ImpliesKeyword, node.OperatorToken.Kind());
            Assert.Equal("a implies b", node.NormalizeWhitespace().ToFullString());
        }
    }
}
