// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.IO;
using Microsoft.CodeAnalysis.CSharp.Test.Utilities;
using Microsoft.CodeAnalysis.Test.Utilities;
using Roslyn.Test.Utilities;
using Xunit;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: diagnostics of the old operator in the condition of a postcondition, as described in
    /// C-Sharp-V/Doc/OldOperator-Specification.md.
    /// </summary>
    public class OldOperatorTests : CSharpTestBase
    {
        // In MethodSource, the condition starts at line 3, column 35.
        private const int ConditionLine = 3;
        private const int ConditionColumn = 35;

        private static CSharpCompilation CreateCompilationWithPostconditions(string source, DocumentationMode documentationMode = DocumentationMode.Diagnose)
        {
            return CreateCompilation(source, targetFramework: TargetFramework.NetCoreApp, parseOptions: TestOptions.Regular.WithDocumentationMode(documentationMode));
        }

        private static string MethodSource(string condition, string method, string otherMembers = "")
        {
            return $$"""
                internal class C
                {
                    /// <postcondition condition="{{condition}}">The postcondition.</postcondition>
                    {{method}}
                    {{otherMembers}}
                }
                """;
        }

        [Theory]
        [InlineData("Count == old Count + 1")]
        [InlineData("(old Items).Count == Items.Count")]
        [InlineData("old Items.Count &lt; Items.Count")]
        [InlineData("old (old Count)")]
        [InlineData("old 5 == 5")]
        [InlineData("old @old == @old")]
        [InlineData("System.Linq.Enumerable.All(Items, i => i &gt; old Count)")]
        public void Valid(string condition)
        {
            // The compiler does not bind conditions: an operand that the C#V analyzer reports, such as another old operator,
            // is not reported by the compiler.
            var source = MethodSource(condition, "void M() => Count++;", "int Count { get; set; } int old => 0; System.Collections.Generic.List<int> Items { get; } = [];");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void ResultInOperand()
        {
            var source = MethodSource("result == old result.Length", "int M() => 0;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 14));
        }

        [Fact]
        public void ResultInOperand_NoReturnValue()
        {
            // The keyword is reported once, even if it is invalid for two reasons.
            var source = MethodSource("old result != null", "void M() { }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 4));
        }

        [Fact]
        public void ResultInNestedOperand()
        {
            var source = MethodSource("old (Count + old (result))", "int M() => 0;", "int Count { get; set; }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 18));
        }

        [Fact]
        public void EscapedResultInOperand()
        {
            var source = MethodSource("result == old @result", "int M(int result) => result;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void NameOf()
        {
            var source = MethodSource("nameof(old Count) != null", "void M() { }", "int Count { get; set; }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_ExpressionHasNoName, "old Count").WithLocation(ConditionLine, ConditionColumn + 7));
        }

        [Fact]
        public void NameOf_MethodInScope()
        {
            var source = MethodSource("nameof(old Count)", "void M() { }", "static bool nameof(int value) => value != 0; int Count { get; set; }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void NameOf_Escaped()
        {
            var source = MethodSource("nameof(@old) != null", "void M(int old) { }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void Entities()
        {
            // The location is that of result in the source, after the entities.
            var source = MethodSource("b &amp;&amp; old result != null", "string M(bool b) => null;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 17));
        }

        [Theory]
        [InlineData("old -result")]
        [InlineData("old old result")]
        [InlineData("old result.")]
        [InlineData("Count == old")]
        public void SyntaxError(string condition)
        {
            // A condition with a syntax error is not checked: the C#V analyzer reports it.
            var comp = CreateCompilationWithPostconditions(MethodSource(condition, "void M() { }"));
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void Precondition()
        {
            // In a precondition, old is an identifier, and the compiler does not check the condition.
            var source = """
                internal class C
                {
                    /// <precondition condition="old(result)">The precondition.</precondition>
                    void M() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Theory]
        [InlineData("set", "Count == old Count + value")]
        [InlineData("get", "result == old Count")]
        public void PropertyAccessors(string accessor, string condition)
        {
            var source = $$"""
                internal class C
                {
                    /// <postcondition accessor="{{accessor}}" condition="{{condition}}">The postcondition.</postcondition>
                    public int Count { get; set => field += value; }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void PropertyAccessor_ResultInOperand()
        {
            var source = """
                internal class C
                {
                    /// <postcondition accessor="get" condition="result == old result">The postcondition.</postcondition>
                    public int Count => 0;
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 64));
        }

        [Fact]
        public void Constructor()
        {
            var source = MethodSource("Count == old Count + start", "public C(int start) { Count += start; }", "public int Count { get; } = 1;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void ImpliesOperator()
        {
            var source = MethodSource("result implies Count == old Count + 1", "bool M() => ++Count > 0;", "int Count { get; set; }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void DocumentationFile()
        {
            var source = """
                /// <summary>The class.</summary>
                public class C
                {
                    /// <summary>The method.</summary>
                    /// <param name="old">The parameter.</param>
                    /// <postcondition condition="Count == old Count + @old">The postcondition.</postcondition>
                    public void M(int old) => Count += old;

                    /// <summary>The count.</summary>
                    public int Count { get; private set; }
                }
                """;

            var comp = CreateCompilation(source, parseOptions: TestOptions.RegularWithDocumentationComments, assemblyName: "Test");
            var actual = GetDocumentationCommentText(comp);
            var expected = """
                <?xml version="1.0"?>
                <doc>
                    <assembly>
                        <name>Test</name>
                    </assembly>
                    <members>
                        <member name="T:C">
                            <summary>The class.</summary>
                        </member>
                        <member name="M:C.M(System.Int32)">
                            <summary>The method.</summary>
                            <param name="old">The parameter.</param>
                            <postcondition condition="Count == old Count + @old">The postcondition.</postcondition>
                        </member>
                        <member name="P:C.Count">
                            <summary>The count.</summary>
                        </member>
                    </members>
                </doc>
                """;
            AssertEx.Equal(expected, actual);
        }

        [Fact]
        public void GeneratedCode()
        {
            var source = MethodSource("Count == old Count + 1", "void M() => Count++;", "int Count { get; set; }");

            var withPostconditions = EmitDeterministic(CreateCompilationWithPostconditions(source));
            var withoutDocumentation = EmitDeterministic(CreateCompilationWithPostconditions(source, DocumentationMode.None));
            AssertEx.Equal(withoutDocumentation, withPostconditions);
        }

        private static byte[] EmitDeterministic(CSharpCompilation comp)
        {
            comp = comp.WithAssemblyName("Test").WithOptions(comp.Options.WithDeterministic(true));
            comp.VerifyDiagnostics();

            // No PDB: it records the parse options, which differ by their documentation mode.
            using var stream = new MemoryStream();
            var result = comp.Emit(stream);
            Assert.True(result.Success);
            return stream.ToArray();
        }
    }
}
