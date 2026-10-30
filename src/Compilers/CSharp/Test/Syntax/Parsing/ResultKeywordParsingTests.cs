// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp.Test.Utilities;
using Microsoft.CodeAnalysis.Test.Utilities;
using Xunit;
using Xunit.Abstractions;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: parsing of the result keyword in the condition of a postcondition, as described in
    /// C-Sharp-V/Doc/ResultKeyword-Specification.md.
    /// </summary>
    public class ResultKeywordParsingTests : ParsingTests
    {
        public ResultKeywordParsingTests(ITestOutputHelper output) : base(output)
        {
        }

        private void UsingCondition(string text, params DiagnosticDescription[] expectedErrors)
        {
            UsingNode(text, SyntaxFactory.ParsePostconditionCondition(text, options: null), expectedErrors);
        }

        /// <summary>
        /// Parses a condition that has no syntax error, and describes its result tokens.
        /// </summary>
        private static string ParseAndDescribe(string condition)
        {
            var expression = SyntaxFactory.ParsePostconditionCondition(condition, options: null);
            Assert.Equal(condition, expression.ToFullString());
            Assert.Empty(expression.GetDiagnostics());
            return DescribeResultTokens(expression);
        }

        /// <summary>
        /// Describes each token whose text is result or @result, with its parent, as in "ResultKeyword&lt;ResultExpression".
        /// </summary>
        private static string DescribeResultTokens(ExpressionSyntax expression)
        {
            var tokens = expression.DescendantTokens().Where(t => t.Text is "result" or "@result");
            return string.Join(" | ", tokens.Select(t => $"{t.Kind()}<{t.Parent.Kind()}"));
        }

        [Fact]
        public void SimpleName()
        {
            UsingCondition("result");

            N(SyntaxKind.ResultExpression);
            {
                N(SyntaxKind.ResultKeyword);
            }
            EOF();
        }

        [Fact]
        public void MemberAccess()
        {
            UsingCondition("result.Length > 0");

            N(SyntaxKind.GreaterThanExpression);
            {
                N(SyntaxKind.SimpleMemberAccessExpression);
                {
                    N(SyntaxKind.ResultExpression);
                    {
                        N(SyntaxKind.ResultKeyword);
                    }
                    N(SyntaxKind.DotToken);
                    N(SyntaxKind.IdentifierName);
                    {
                        N(SyntaxKind.IdentifierToken, "Length");
                    }
                }
                N(SyntaxKind.GreaterThanToken);
                N(SyntaxKind.NumericLiteralExpression);
                {
                    N(SyntaxKind.NumericLiteralToken, "0");
                }
            }
            EOF();
        }

        [Fact]
        public void EscapedIdentifier()
        {
            UsingCondition("@result");

            N(SyntaxKind.IdentifierName);
            {
                N(SyntaxKind.IdentifierToken, "@result");
            }
            EOF();
        }

        [Theory]
        [InlineData("result()", "ResultKeyword<ResultExpression")]
        [InlineData("result[0]", "ResultKeyword<ResultExpression")]
        [InlineData("(result)", "ResultKeyword<ResultExpression")]
        [InlineData("!result", "ResultKeyword<ResultExpression")]
        [InlineData("result is not null", "ResultKeyword<ResultExpression")]
        [InlineData("result?.Length", "ResultKeyword<ResultExpression")]
        [InlineData("nameof(result)", "ResultKeyword<ResultExpression")]
        [InlineData("nameof(result.Length)", "ResultKeyword<ResultExpression")]
        [InlineData("x => result", "ResultKeyword<ResultExpression")]
        [InlineData("$\"{result}\"", "ResultKeyword<ResultExpression")]
        [InlineData("$\"{result,10:x}\"", "ResultKeyword<ResultExpression")]
        [InlineData("from x in xs select result", "ResultKeyword<ResultExpression")]
        [InlineData("result is false || @result is not null", "ResultKeyword<ResultExpression | IdentifierToken<IdentifierName")]
        [InlineData("items.All(@result => result >= @result)", "IdentifierToken<Parameter | ResultKeyword<ResultExpression | IdentifierToken<IdentifierName")]
        public void KeywordPositions(string condition, string expected)
        {
            Assert.Equal(expected, ParseAndDescribe(condition));
        }

        [Theory]
        [InlineData("this.result", "IdentifierToken<IdentifierName")]
        [InlineData("C.result", "IdentifierToken<IdentifierName")]
        [InlineData("x?.result", "IdentifierToken<IdentifierName")]
        [InlineData("typeof(C.result)", "IdentifierToken<IdentifierName")]
        [InlineData("global::result", "IdentifierToken<IdentifierName")]
        [InlineData("result::C", "IdentifierToken<IdentifierName")]
        [InlineData("typeof(result)", "IdentifierToken<IdentifierName")]
        [InlineData("default(result)", "IdentifierToken<IdentifierName")]
        [InlineData("(result)x", "IdentifierToken<IdentifierName")]
        [InlineData("x is result", "IdentifierToken<IdentifierName")]
        [InlineData("IsValid(result: 0)", "IdentifierToken<IdentifierName")]
        [InlineData("x is { result: 0 }", "IdentifierToken<IdentifierName")]
        [InlineData("x is { result.Length: 0 }", "IdentifierToken<IdentifierName")]
        [InlineData("new { result = 0 }", "IdentifierToken<IdentifierName")]
        [InlineData("x is int result", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("result => true", "IdentifierToken<Parameter")]
        [InlineData("from result in xs select @result", "IdentifierToken<FromClause | IdentifierToken<IdentifierName")]
        [InlineData("Result", "")]
        public void IdentifierPositions(string condition, string expected)
        {
            Assert.Equal(expected, ParseAndDescribe(condition));
        }

        [Fact]
        public void DocumentationCommentTree()
        {
            // The condition stays text in the documentation comment: it is parsed in its own tree.
            var source = """
                class C
                {
                    /// <postcondition condition="result != null &amp;&amp; @result != null">The postcondition.</postcondition>
                    string M(string result) => result;
                }
                """;

            var tree = SyntaxFactory.ParseSyntaxTree(source, TestOptions.RegularWithDocumentationComments);
            var attribute = tree.GetRoot().DescendantNodes(descendIntoTrivia: true).OfType<XmlAttributeSyntax>().Single();

            var textAttribute = Assert.IsType<XmlTextAttributeSyntax>(attribute);
            Assert.Equal("condition", textAttribute.Name.LocalName.ValueText);
            Assert.Equal("result != null && @result != null", string.Concat(textAttribute.TextTokens.Select(t => t.ValueText)));
            Assert.Empty(tree.GetRoot().DescendantNodes(descendIntoTrivia: true).OfType<ResultExpressionSyntax>());
        }

        [Fact]
        public void IdentifierInRegularCode()
        {
            var expression = SyntaxFactory.ParseExpression("result.Length");

            Assert.Equal("IdentifierToken<IdentifierName", DescribeResultTokens(expression));
            var token = expression.DescendantTokens().First();
            Assert.Equal(SyntaxKind.IdentifierToken, token.ContextualKind());
        }

        [Fact]
        public void NotInContextualKeywordTable()
        {
            Assert.Equal(SyntaxKind.None, SyntaxFacts.GetContextualKeywordKind("result"));
            Assert.Equal(SyntaxKind.None, SyntaxFacts.GetKeywordKind("result"));
        }

        [Fact]
        public void KeywordKindFacts()
        {
            Assert.Equal("result", SyntaxFacts.GetText(SyntaxKind.ResultKeyword));
            Assert.True(SyntaxFacts.IsContextualKeyword(SyntaxKind.ResultKeyword));
            Assert.True(SyntaxFacts.IsKeywordKind(SyntaxKind.ResultKeyword));
            Assert.False(SyntaxFacts.IsReservedKeyword(SyntaxKind.ResultKeyword));
            Assert.Contains(SyntaxKind.ResultKeyword, SyntaxFacts.GetContextualKeywordKinds());
        }

        [Fact]
        public void SyntaxFactoryNode()
        {
            var node = SyntaxFactory.ResultExpression();

            Assert.Equal(SyntaxKind.ResultExpression, node.Kind());
            Assert.Equal("result", node.ToFullString());
        }
    }
}
