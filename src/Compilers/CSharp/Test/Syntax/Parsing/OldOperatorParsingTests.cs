// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp.Test.Utilities;
using Microsoft.CodeAnalysis.Test.Utilities;
using Xunit;
using Xunit.Abstractions;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: parsing of the old operator in the condition of a postcondition, as described in
    /// C-Sharp-V/Doc/OldOperator-Specification.md.
    /// </summary>
    public class OldOperatorParsingTests : ParsingTests
    {
        public OldOperatorParsingTests(ITestOutputHelper output) : base(output)
        {
        }

        private static readonly CSharpParseOptions PostconditionOptions =
            CSharpParseOptions.Default.WithFeatures([new KeyValuePair<string, string>("csharpv-postcondition", "true")]);

        private void UsingCondition(string text, params DiagnosticDescription[] expectedErrors)
        {
            UsingNode(text, SyntaxFactory.ParsePostconditionCondition(text, options: null), expectedErrors);
        }

        /// <summary>
        /// Parses a condition that has no syntax error, and describes each old operator with its operand and the kind of its
        /// parent, as in "old(Count)&lt;AddExpression".
        /// </summary>
        private static string ParseAndDescribe(string condition)
        {
            var expression = SyntaxFactory.ParsePostconditionCondition(condition, options: null);
            Assert.Equal(condition, expression.ToFullString());
            Assert.Empty(expression.GetDiagnostics());
            return DescribeOldExpressions(expression);
        }

        private static string DescribeOldExpressions(ExpressionSyntax expression)
        {
            var nodes = expression.DescendantNodesAndSelf().OfType<PrefixUnaryExpressionSyntax>().Where(n => n.IsKind(SyntaxKind.OldExpression));
            return string.Join(" | ", nodes.Select(n => $"old({n.Operand})<{n.Parent?.Kind().ToString() ?? "None"}"));
        }

        /// <summary>
        /// Parses a condition that has no syntax error, and describes each token whose text is old or @old, with its parent.
        /// </summary>
        private static string ParseAndDescribeTokens(string condition)
        {
            var expression = SyntaxFactory.ParsePostconditionCondition(condition, options: null);
            Assert.Equal(condition, expression.ToFullString());
            Assert.Empty(expression.GetDiagnostics());
            return DescribeOldTokens(expression);
        }

        private static string DescribeOldTokens(ExpressionSyntax expression)
        {
            var tokens = expression.DescendantTokens().Where(t => t.Text is "old" or "@old");
            return string.Join(" | ", tokens.Select(t => $"{t.Kind()}<{t.Parent.Kind()}"));
        }

        [Fact]
        public void SimpleOperand()
        {
            UsingCondition("Count == old Count + 1");

            N(SyntaxKind.EqualsExpression);
            {
                N(SyntaxKind.IdentifierName);
                {
                    N(SyntaxKind.IdentifierToken, "Count");
                }
                N(SyntaxKind.EqualsEqualsToken);
                N(SyntaxKind.AddExpression);
                {
                    N(SyntaxKind.OldExpression);
                    {
                        N(SyntaxKind.OldKeyword);
                        N(SyntaxKind.IdentifierName);
                        {
                            N(SyntaxKind.IdentifierToken, "Count");
                        }
                    }
                    N(SyntaxKind.PlusToken);
                    N(SyntaxKind.NumericLiteralExpression);
                    {
                        N(SyntaxKind.NumericLiteralToken, "1");
                    }
                }
            }
            EOF();
        }

        [Fact]
        public void MemberAccessOperand()
        {
            UsingCondition("old Items.Count");

            N(SyntaxKind.OldExpression);
            {
                N(SyntaxKind.OldKeyword);
                N(SyntaxKind.SimpleMemberAccessExpression);
                {
                    N(SyntaxKind.IdentifierName);
                    {
                        N(SyntaxKind.IdentifierToken, "Items");
                    }
                    N(SyntaxKind.DotToken);
                    N(SyntaxKind.IdentifierName);
                    {
                        N(SyntaxKind.IdentifierToken, "Count");
                    }
                }
            }
            EOF();
        }

        [Theory]
        [InlineData("old Count", "old(Count)<None")]
        [InlineData("old Items.Count", "old(Items.Count)<None")]
        [InlineData("(old Items).Count", "old(Items)<ParenthesizedExpression")]
        [InlineData("old x?.Value", "old(x?.Value)<None")]
        [InlineData("old x!", "old(x!)<None")]
        [InlineData("old F(x)[0]", "old(F(x)[0])<None")]
        [InlineData("old Count + 1", "old(Count)<AddExpression")]
        [InlineData("old x is null", "old(x)<IsPatternExpression")]
        [InlineData("old x == y", "old(x)<EqualsExpression")]
        [InlineData("old x..y", "old(x)<RangeExpression")]
        [InlineData("-old x", "old(x)<UnaryMinusExpression")]
        [InlineData("!old IsEmpty", "old(IsEmpty)<LogicalNotExpression")]
        [InlineData("old (-x)", "old((-x))<None")]
        [InlineData("old ((int)x)", "old(((int)x))<None")]
        [InlineData("old(x)", "old((x))<None")]
        [InlineData("old [1, 2]", "old([1, 2])<None")]
        [InlineData("old (old x)", "old((old x))<None | old(x)<ParenthesizedExpression")]
        [InlineData("old 5", "old(5)<None")]
        [InlineData("old this", "old(this)<None")]
        [InlineData("old @old", "old(@old)<None")]
        [InlineData("result implies Count == old Count + 1", "old(Count)<AddExpression")]
        [InlineData("old Items.Count(i => i > 0)", "old(Items.Count(i => i > 0))<None")]
        [InlineData("items.All(i => i > old Minimum)", "old(Minimum)<GreaterThanExpression")]
        [InlineData("nameof(old x)", "old(x)<Argument")]
        [InlineData("$\"{old x}\"", "old(x)<Interpolation")]
        [InlineData("x is > 0 && old x is > 0", "old(x)<IsPatternExpression")]
        public void OperatorAndOperand(string condition, string expected)
        {
            Assert.Equal(expected, ParseAndDescribe(condition));
        }

        [Theory]
        [InlineData("this.old", "IdentifierToken<IdentifierName")]
        [InlineData("C.old", "IdentifierToken<IdentifierName")]
        [InlineData("x?.old", "IdentifierToken<IdentifierName")]
        [InlineData("typeof(C.old)", "IdentifierToken<IdentifierName")]
        [InlineData("global::old", "IdentifierToken<IdentifierName")]
        [InlineData("old::C", "IdentifierToken<IdentifierName")]
        [InlineData("typeof(old)", "IdentifierToken<IdentifierName")]
        [InlineData("default(old)", "IdentifierToken<IdentifierName")]
        [InlineData("(old)x", "IdentifierToken<IdentifierName")]
        [InlineData("x is old", "IdentifierToken<IdentifierName")]
        [InlineData("IsValid(old: 0)", "IdentifierToken<IdentifierName")]
        [InlineData("x is { old: 0 }", "IdentifierToken<IdentifierName")]
        [InlineData("x is { old.Length: 0 }", "IdentifierToken<IdentifierName")]
        [InlineData("new { old = 0 }", "IdentifierToken<IdentifierName")]
        [InlineData("x is int old", "IdentifierToken<SingleVariableDesignation")]
        [InlineData("@old + 1", "IdentifierToken<IdentifierName")]
        [InlineData("@old(x)", "IdentifierToken<IdentifierName")]
        [InlineData("Old", "")]
        public void IdentifierPositions(string condition, string expected)
        {
            Assert.Equal(expected, ParseAndDescribeTokens(condition));
        }

        [Theory]
        [InlineData("old -x")]
        [InlineData("old !IsEmpty")]
        [InlineData("old (int)x")]
        [InlineData("old old x")]
        [InlineData("old + 1")]
        [InlineData("old - x")]
        [InlineData("old.Count")]
        [InlineData("Count == old")]
        [InlineData("old => true")]
        public void SyntaxErrors(string condition)
        {
            var expression = SyntaxFactory.ParsePostconditionCondition(condition, options: null);

            Assert.Equal(condition, expression.ToFullString());
            Assert.Contains(expression.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
            Assert.NotEmpty(expression.DescendantNodesAndSelf().Where(n => n.IsKind(SyntaxKind.OldExpression)));
        }

        [Fact]
        public void IdentifierInRegularCode()
        {
            var expression = SyntaxFactory.ParseExpression("old.Count + old(x)");

            Assert.Empty(expression.GetDiagnostics());
            Assert.Equal("IdentifierToken<IdentifierName | IdentifierToken<IdentifierName", DescribeOldTokens(expression));
            Assert.Equal(SyntaxKind.IdentifierToken, expression.DescendantTokens().First().ContextualKind());
        }

        [Fact]
        public void ParseExpressionWithFeature()
        {
            var expression = SyntaxFactory.ParseExpression("result == old Count", options: PostconditionOptions);

            Assert.Empty(expression.GetDiagnostics());
            Assert.Equal("old(Count)<EqualsExpression", DescribeOldExpressions(expression));
            Assert.Single(expression.DescendantNodes().OfType<ResultExpressionSyntax>());
        }

        [Fact]
        public void ParseExpressionWithFeatureWithoutValue()
        {
            var options = CSharpParseOptions.Default.WithFeatures([new KeyValuePair<string, string>("csharpv-postcondition", string.Empty)]);
            var expression = SyntaxFactory.ParseExpression("old Count", options: options);

            Assert.Empty(expression.GetDiagnostics());
            Assert.Equal("old(Count)<None", DescribeOldExpressions(expression));
        }

        [Fact]
        public void ParseExpressionWithoutFeature()
        {
            var expression = SyntaxFactory.ParseExpression("old Count");

            Assert.NotEmpty(expression.GetDiagnostics());
            Assert.Empty(expression.DescendantNodesAndSelf().Where(n => n.IsKind(SyntaxKind.OldExpression)));
        }

        [Fact]
        public void SyntaxTreeWithFeature()
        {
            // The feature affects only the parsing of a standalone expression: in a syntax tree, result and old are identifiers.
            var source = """
                class C
                {
                    int M(int old)
                    {
                        var result = old + 1;
                        return result;
                    }
                }
                """;

            var tree = SyntaxFactory.ParseSyntaxTree(source, PostconditionOptions);

            Assert.Empty(tree.GetDiagnostics());
            Assert.Empty(tree.GetRoot().DescendantNodes().Where(n => n.IsKind(SyntaxKind.OldExpression) || n.IsKind(SyntaxKind.ResultExpression)));
        }

        [Fact]
        public void DocumentationCommentTree()
        {
            // The condition stays text in the documentation comment: it is parsed in its own tree.
            var source = """
                class C
                {
                    int Count;

                    /// <postcondition condition="Count == old Count + 1">The postcondition.</postcondition>
                    void M() => Count++;
                }
                """;

            var tree = SyntaxFactory.ParseSyntaxTree(source, TestOptions.RegularWithDocumentationComments);

            Assert.Empty(tree.GetDiagnostics());
            Assert.Empty(tree.GetRoot().DescendantNodes(descendIntoTrivia: true).Where(n => n.IsKind(SyntaxKind.OldExpression)));
        }

        [Fact]
        public void NotInContextualKeywordTable()
        {
            Assert.Equal(SyntaxKind.None, SyntaxFacts.GetContextualKeywordKind("old"));
            Assert.Equal(SyntaxKind.None, SyntaxFacts.GetKeywordKind("old"));
        }

        [Fact]
        public void KeywordKindFacts()
        {
            Assert.Equal("old", SyntaxFacts.GetText(SyntaxKind.OldKeyword));
            Assert.True(SyntaxFacts.IsContextualKeyword(SyntaxKind.OldKeyword));
            Assert.True(SyntaxFacts.IsKeywordKind(SyntaxKind.OldKeyword));
            Assert.False(SyntaxFacts.IsReservedKeyword(SyntaxKind.OldKeyword));
            Assert.Contains(SyntaxKind.OldKeyword, SyntaxFacts.GetContextualKeywordKinds());
            Assert.Equal(SyntaxKind.OldExpression, SyntaxFacts.GetPrefixUnaryExpression(SyntaxKind.OldKeyword));
        }

        [Fact]
        public void SyntaxFactoryNode()
        {
            var node = SyntaxFactory.PrefixUnaryExpression(SyntaxKind.OldExpression, SyntaxFactory.IdentifierName("Count"));

            Assert.Equal(SyntaxKind.OldKeyword, node.OperatorToken.Kind());
            Assert.Equal("oldCount", node.ToFullString());
            Assert.Equal("old Count", node.NormalizeWhitespace().ToFullString());
        }
    }
}
