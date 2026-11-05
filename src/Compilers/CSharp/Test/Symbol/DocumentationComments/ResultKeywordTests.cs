// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Test.Utilities;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Test.Utilities;
using Roslyn.Test.Utilities;
using Xunit;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: diagnostics of the result keyword in the condition of a postcondition, as described in
    /// C-Sharp-V/Doc/ResultKeyword-Specification.md.
    /// </summary>
    public class ResultKeywordTests : CSharpTestBase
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

        #region Return types

        [Theory]
        [InlineData("void M() { }")]
        [InlineData("async void M() { await System.Threading.Tasks.Task.Yield(); }")]
        [InlineData("System.Threading.Tasks.Task M() => throw null;")]
        [InlineData("async System.Threading.Tasks.Task M() { await System.Threading.Tasks.Task.Yield(); }")]
        [InlineData("System.Threading.Tasks.ValueTask M() => throw null;")]
        [InlineData("async System.Threading.Tasks.ValueTask M() { await System.Threading.Tasks.Task.Yield(); }")]
        public void NoReturnValue(string method)
        {
            var comp = CreateCompilationWithPostconditions(MethodSource("result != null", method));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn));
        }

        [Fact]
        public void NoReturnValue_ParameterAndMemberCalledResult()
        {
            var source = MethodSource("result == @result || nameof(result) == null", "void M(string result) { }", "string result;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 28),
                // (5,12): warning CS0169: The field 'C.result' is never used
                Diagnostic(ErrorCode.WRN_UnreferencedField, "result").WithArguments("C.result").WithLocation(5, 12));
        }

        [Theory]
        [InlineData("string M() => null;")]
        [InlineData("int M() => 0;")]
        [InlineData("ref int M() => throw null;")]
        [InlineData("System.Threading.Tasks.Task<int> M() => null;")]
        [InlineData("async System.Threading.Tasks.Task<int> M() { await System.Threading.Tasks.Task.Yield(); return 0; }")]
        [InlineData("System.Threading.Tasks.ValueTask<string> M() => default;")]
        [InlineData("MyTask M() => null;")]
        public void ReturnValue(string method)
        {
            var source = MethodSource("result != null &amp;&amp; System.Linq.Enumerable.All(items, @result => result.Equals(@result))", method, "class MyTask { }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void ExplicitInterfaceImplementation()
        {
            var source = """
                internal interface I
                {
                    void M();
                }

                internal class C : I
                {
                    /// <postcondition condition="result">The postcondition.</postcondition>
                    void I.M() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(8, 35));
        }

        #endregion

        #region Constructors

        [Fact]
        public void Constructor()
        {
            var source = MethodSource("result != null", "public C() { }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn));
        }

        [Fact]
        public void Constructor_ParameterAndMemberCalledResult()
        {
            var source = MethodSource("result == @result || nameof(result) == null", "C(string result) { }", "string result;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 28),
                // (5,12): warning CS0169: The field 'C.result' is never used
                Diagnostic(ErrorCode.WRN_UnreferencedField, "result").WithArguments("C.result").WithLocation(5, 12));
        }

        [Fact]
        public void Constructor_Escaped()
        {
            var source = MethodSource("@result != null &amp;&amp; nameof(@result) != null", "C(string result) { }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void Constructor_StructAndThisInitializer()
        {
            var source = """
                internal struct S
                {
                    /// <postcondition condition="result">The postcondition.</postcondition>
                    public S() { }

                    /// <postcondition condition="result">The postcondition.</postcondition>
                    public S(int x) : this() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35));
        }

        [Theory]
        [InlineData("class")]
        [InlineData("struct")]
        [InlineData("record")]
        [InlineData("record class")]
        [InlineData("record struct")]
        public void PrimaryConstructor(string kind)
        {
            var source = $$"""
                /// <postcondition condition="result">The postcondition.</postcondition>
                internal {{kind}} C()
                {
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(1, 31));
        }

        [Fact]
        public void PrimaryConstructor_Escaped()
        {
            var source = """
                /// <param name="result">The parameter.</param>
                /// <postcondition condition="@result != null">The postcondition.</postcondition>
                internal class C(string result)
                {
                    public string Result => result;
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void PrimaryConstructor_PartialType()
        {
            var source = """
                /// <postcondition condition="result">On the part with the parameter list.</postcondition>
                internal partial class C()
                {
                }

                /// <postcondition condition="result">On another part.</postcondition>
                internal partial class C
                {
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(1, 31),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 31));
        }

        [Fact]
        public void PartialConstructors()
        {
            var source = """
                internal partial class C
                {
                    /// <postcondition condition="result">On the definition.</postcondition>
                    public partial C();

                    /// <postcondition condition="result">On the implementation.</postcondition>
                    public partial C() { }

                    /// <postcondition condition="result">On the definition, with an implementation without comment.</postcondition>
                    public partial C(int x);

                    public partial C(int x) { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(9, 35));
        }

        [Fact]
        public void Constructor_InheritDoc()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result != null">The result is not null.</postcondition>
                    public static string M() => null;

                    /// <inheritdoc cref="M"/>
                    public C() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        #endregion

        #region Properties and indexers

        // In PropertySource, as in MethodSource, the condition starts at line 3, column 35.
        private static string PropertySource(string condition, string accessor, string property, string otherMembers = "")
        {
            var accessorAttribute = accessor is null ? "" : $" accessor=\"{accessor}\"";

            return $$"""
                internal class C
                {
                    /// <postcondition condition="{{condition}}"{{accessorAttribute}}>The postcondition.</postcondition>
                    {{property}}
                    {{otherMembers}}
                }
                """;
        }

        [Theory]
        [InlineData(null, "int P { get; set; }")]
        [InlineData(null, "int P { get; init; }")]
        [InlineData(null, "int P { set { } }")]
        [InlineData(null, "public int P { get; private set; }")]
        [InlineData(null, "static int P { get; set; }")]
        [InlineData(null, "int this[int i] { get => 0; set { } }")]
        [InlineData(null, "System.Threading.Tasks.Task P => null;")]
        [InlineData("set", "int P { get; set; }")]
        [InlineData("set", "int P { get; init; }")]
        [InlineData("set", "int P { set { } }")]
        [InlineData("set", "int this[int i] { get => 0; set { } }")]
        [InlineData("get", "System.Threading.Tasks.Task P => null;")]
        [InlineData("get", "System.Threading.Tasks.ValueTask P { get; set; }")]
        public void Property_NoReturnValue(string accessor, string property)
        {
            var comp = CreateCompilationWithPostconditions(PropertySource("result == 0", accessor, property));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn));
        }

        [Theory]
        [InlineData(null, "int P => 0;")]
        [InlineData(null, "int P { get; }")]
        [InlineData(null, "ref int P => throw null;")]
        [InlineData(null, "static int P => 0;")]
        [InlineData(null, "int this[int i] => 0;")]
        [InlineData(null, "System.Threading.Tasks.Task<int> P => null;")]
        [InlineData("get", "int P { get; set; }")]
        [InlineData("get", "int P { get; init; }")]
        [InlineData("get", "public int P { get; private set; }")]
        [InlineData("get", "int this[int i] { get => 0; set { } }")]
        [InlineData("get", "System.Threading.Tasks.ValueTask<int> P { get; set; }")]
        public void Property_ReturnValue(string accessor, string property)
        {
            var comp = CreateCompilationWithPostconditions(PropertySource("result == 0", accessor, property));
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void Property_ExplicitInterfaceImplementation()
        {
            var source = """
                internal interface I
                {
                    int P { get; set; }
                    int Q { get; }
                }

                internal class C : I
                {
                    /// <postcondition condition="result == 0">The postcondition.</postcondition>
                    int I.P { get; set; }

                    /// <postcondition condition="result == 0">The postcondition.</postcondition>
                    int I.Q => 0;
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(9, 35));
        }

        [Theory]
        [InlineData("Get", "int P { get; set; }")]
        [InlineData("SET", "int P { get; set; }")]
        [InlineData("", "int P { get; set; }")]
        [InlineData(" get", "int P { get; set; }")]
        [InlineData("init", "int P { get; init; }")]
        [InlineData("add", "int P { get; set; }")]
        [InlineData("set", "int P => 0;")]
        [InlineData("set", "int this[int i] => 0;")]
        [InlineData("get", "int P { set { } }")]
        public void Property_InvalidAccessor(string accessor, string property)
        {
            var comp = CreateCompilationWithPostconditions(PropertySource("result == 0", accessor, property));
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void Property_AccessorEntities()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result == 0" accessor="&#103;et">On the get accessor.</postcondition>
                    int P { get; set; }

                    /// <postcondition condition="result == 0" accessor="&#115;et">On the set accessor.</postcondition>
                    int Q { get; set; }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35));
        }

        [Fact]
        public void Property_AccessorBeforeCondition()
        {
            var source = """
                internal class C
                {
                    /// <postcondition accessor="set" condition="result == 0">The postcondition.</postcondition>
                    int P { get; set; }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 50));
        }

        [Fact]
        public void Property_ReportedOnce()
        {
            var source = PropertySource("result == 0 || result == 1", null, "int this[int i] { get => 0; set { } }");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 15));
        }

        [Fact]
        public void Indexer_ParameterCalledResult()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result == @result" accessor="get">On the get accessor.</postcondition>
                    int this[int result] { get => result; set { } }

                    /// <postcondition condition="result == @result" accessor="set">On the set accessor.</postcondition>
                    int this[string result] { get => 0; set { } }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35));
        }

        [Fact]
        public void Property_NameOf()
        {
            var source = PropertySource("nameof(result).Length > 0 || nameof(result.Length) == null", "get", "string P { get; set; }", "string result;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_ExpressionHasNoName, "result").WithLocation(ConditionLine, ConditionColumn + 7),
                Diagnostic(ErrorCode.ERR_SubexpressionNotInNameof, "result").WithLocation(ConditionLine, ConditionColumn + 36),
                // (5,12): warning CS0169: The field 'C.result' is never used
                Diagnostic(ErrorCode.WRN_UnreferencedField, "result").WithArguments("C.result").WithLocation(5, 12));
        }

        [Fact]
        public void Property_NameOf_MethodInScope()
        {
            var source = PropertySource("nameof(result)", "get", "string P { get; set; }", "static bool nameof(string value) => value != null;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void AccessorAttributeOnMethodOrConstructor()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result" accessor="get">The attribute is ignored.</postcondition>
                    void M() { }

                    /// <postcondition condition="result" accessor="get">The attribute is ignored.</postcondition>
                    C() { }

                    /// <postcondition condition="result != null" accessor="set">The attribute is ignored.</postcondition>
                    string N() => null;
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35));
        }

        [Fact]
        public void PartialProperties()
        {
            var source = """
                internal partial class C
                {
                    /// <postcondition condition="result">On the definition.</postcondition>
                    public partial int P { get; set; }

                    /// <postcondition condition="result">On the implementation.</postcondition>
                    public partial int P { get => 0; set { } }

                    /// <postcondition condition="result" accessor="get">On the definition, with an implementation without comment.</postcondition>
                    public partial int Q { get; set; }

                    public partial int Q { get => 0; set { } }

                    /// <postcondition condition="result" accessor="set">On an indexer.</postcondition>
                    public partial int this[int i] { get; set; }

                    public partial int this[int i] { get => 0; set { } }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(14, 35));
        }

        [Fact]
        public void Property_InheritDoc()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result">The postcondition.</postcondition>
                    public static void M() { }

                    /// <inheritdoc cref="M"/>
                    public int P { get; set; }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 35));
        }

        #endregion

        #region Positions

        [Theory]
        [InlineData("result")]
        [InlineData("result.Length > 0")]
        [InlineData("result()")]
        [InlineData("result[0]")]
        [InlineData("(result)")]
        [InlineData("x => result")]
        [InlineData("$&quot;{result}&quot;")]
        [InlineData("from x in xs select result")]
        public void KeywordPositions(string condition)
        {
            var comp = CreateCompilationWithPostconditions(MethodSource(condition, "void M() { }"));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result"));
        }

        [Theory]
        [InlineData("this.result")]
        [InlineData("C.result")]
        [InlineData("x?.result")]
        [InlineData("typeof(C.result)")]
        [InlineData("global::result")]
        [InlineData("result::C")]
        [InlineData("typeof(result)")]
        [InlineData("default(result)")]
        [InlineData("(result)x")]
        [InlineData("x is result")]
        [InlineData("IsValid(result: 0)")]
        [InlineData("x is { result: 0 }")]
        [InlineData("x is { result.Length: 0 }")]
        [InlineData("new { result = 0 }")]
        [InlineData("@result")]
        [InlineData("Result")]
        public void IdentifierPositions(string condition)
        {
            var comp = CreateCompilationWithPostconditions(MethodSource(condition, "void M() { }"));
            comp.VerifyDiagnostics();
        }

        [Theory]
        [InlineData("x is int result")]
        [InlineData("System.Linq.Enumerable.All(xs, result => true)")]
        [InlineData("(from result in xs select @result) != null")]
        public void Declarations(string condition)
        {
            // A declaration of result without @ is reported by the C#V analyzer, not by the compiler.
            var comp = CreateCompilationWithPostconditions(MethodSource(condition, "void M() { }"));
            comp.VerifyDiagnostics();
        }

        #endregion

        #region nameof

        [Theory]
        [InlineData("string M(string result) => null;")]
        [InlineData("System.Threading.Tasks.Task<string> M() => null;")]
        public void NameOf(string method)
        {
            var source = MethodSource("nameof(result).Length > 0 || nameof(result.Length) == null", method, "string result;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_ExpressionHasNoName, "result").WithLocation(ConditionLine, ConditionColumn + 7),
                Diagnostic(ErrorCode.ERR_SubexpressionNotInNameof, "result").WithLocation(ConditionLine, ConditionColumn + 36),
                // (5,12): warning CS0169: The field 'C.result' is never used
                Diagnostic(ErrorCode.WRN_UnreferencedField, "result").WithArguments("C.result").WithLocation(5, 12));
        }

        [Fact]
        public void NameOf_Escaped()
        {
            var comp = CreateCompilationWithPostconditions(MethodSource("nameof(@result) != null", "string M(string result) => null;"));
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void NameOf_MethodInScope()
        {
            var source = MethodSource("nameof(result)", "string M() => null;", "static bool nameof(string value) => value != null;");

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void NameOf_MethodInBaseType()
        {
            var source = """
                internal class B
                {
                    protected static bool nameof(string value) => value != null;
                }

                internal class C : B
                {
                    /// <postcondition condition="nameof(result)">The postcondition.</postcondition>
                    string M() => null;
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        #endregion

        #region Attribute text

        [Fact]
        public void Entities()
        {
            // The locations are those of result in the source, after the entities.
            var condition = "a &amp;&amp; result &lt; 0 &#38;&#38; r&#101;sult";

            var comp = CreateCompilationWithPostconditions(MethodSource(condition, "void M() { }"));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 13),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "r&#101;sult").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 38));
        }

        [Fact]
        public void MultilineCondition()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="true &amp;&amp;
                    /// result">The postcondition.</postcondition>
                    void M() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(4, 9));
        }

        [Theory]
        [InlineData("result >")]
        [InlineData("result result")]
        [InlineData("")]
        public void SyntaxError(string condition)
        {
            var comp = CreateCompilationWithPostconditions(MethodSource(condition, "void M() { }"));
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void EmptyElement()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result"/>
                    void M() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn));
        }

        [Fact]
        public void MalformedTag()
        {
            var source = """
                internal class C
                {
                    /// <postcondition condition="result" exception="System.Exception">The postcondition.</postcondition>
                    void M() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn));
        }

        [Fact]
        public void BadlyFormedXml()
        {
            // Roslyn does not process a comment with badly formed XML, so its conditions are not checked.
            var source = """
                internal class C
                {
                    /// <postcondition condition="result" condition="true">The postcondition.</postcondition>
                    void M() { }

                    /// <postcondition condition="true && result">The postcondition.</postcondition>
                    void N() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                // (3,43): warning CS1570: XML comment has badly formed XML -- 'Duplicate 'condition' attribute'
                Diagnostic(ErrorCode.WRN_XMLParseError, @"condition=""true""").WithArguments("condition").WithLocation(3, 43),
                // (6,40): warning CS1570: XML comment has badly formed XML -- 'The character(s) '&' cannot be used at this location.'
                Diagnostic(ErrorCode.WRN_XMLParseError, "").WithArguments("&").WithLocation(6, 40),
                // (6,41): warning CS1570: XML comment has badly formed XML -- 'Whitespace is not allowed at this location.'
                Diagnostic(ErrorCode.WRN_XMLParseError, "").WithLocation(6, 41));
        }

        [Fact]
        public void NotChecked()
        {
            var source = """
                internal class C
                {
                    /// <precondition condition="result" exception="System.ArgumentException">The precondition.</precondition>
                    /// <postcondition other="result" condition="true">result</postcondition>
                    /// <see cref="M"/>
                    void M(string result) { }

                    /// <postcondition condition="result">The postcondition.</postcondition>
                    static C() { }

                    /// <postcondition condition="result">The postcondition.</postcondition>
                    event System.Action E { add { } remove { } }

                    /// <postcondition condition="result">The postcondition.</postcondition>
                    public static C operator +(C c) => c;

                    /// <postcondition condition="result">The postcondition.</postcondition>
                    int F;
                }

                /// <postcondition condition="result">On a type without a primary constructor.</postcondition>
                internal class D
                {
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                // (18,9): warning CS0169: The field 'C.F' is never used
                Diagnostic(ErrorCode.WRN_UnreferencedField, "F").WithArguments("C.F").WithLocation(18, 9));
        }

        [Theory]
        [InlineData(DocumentationMode.None)]
        [InlineData(DocumentationMode.Parse)]
        public void NotDiagnosedDocumentationMode(DocumentationMode documentationMode)
        {
            var comp = CreateCompilationWithPostconditions(MethodSource("result", "void M() { }"), documentationMode);
            comp.VerifyDiagnostics();
        }

        #endregion

        #region Partial methods and inheritdoc

        [Fact]
        public void PartialMethods()
        {
            var source = """
                internal partial class C
                {
                    /// <postcondition condition="result">On the definition.</postcondition>
                    partial void M();

                    /// <postcondition condition="result">On the implementation.</postcondition>
                    partial void M() { }

                    /// <postcondition condition="result">On the definition, with an implementation without comment.</postcondition>
                    partial void N();

                    partial void N() { }

                    /// <postcondition condition="result">On a definition without implementation.</postcondition>
                    partial void O();
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(3, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(6, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(9, 35),
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(14, 35));
        }

        [Fact]
        public void InheritDoc()
        {
            var source = """
                internal interface I
                {
                    /// <postcondition condition="result != null">The result is not null.</postcondition>
                    string M();
                }

                internal class C
                {
                    /// <inheritdoc cref="I.M"/>
                    void N() { }
                }
                """;

            var comp = CreateCompilationWithPostconditions(source);
            comp.VerifyDiagnostics();
        }

        #endregion

        #region Output

        [Fact]
        public void DocumentationFile()
        {
            var source = """
                /// <summary>The class.</summary>
                public class C
                {
                    /// <summary>The method.</summary>
                    /// <param name="result">The parameter.</param>
                    /// <postcondition condition="result != null &amp;&amp; @result != null">The postcondition.</postcondition>
                    public string M(string result) => result;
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
                        <member name="M:C.M(System.String)">
                            <summary>The method.</summary>
                            <param name="result">The parameter.</param>
                            <postcondition condition="result != null &amp;&amp; @result != null">The postcondition.</postcondition>
                        </member>
                    </members>
                </doc>
                """;
            AssertEx.Equal(expected, actual);
        }

        [Fact]
        public void GeneratedCode()
        {
            var source = MethodSource("result != null", "string M() => null;");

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

        #endregion

        #region Implies operator

        [Fact]
        public void ImpliesOperator()
        {
            // C#V: the implies operator combines with result, as described in C-Sharp-V/Doc/ImpliesOperator-Specification.md.
            var comp = CreateCompilationWithPostconditions(MethodSource("result implies b", "bool M(bool b) => b;"));
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void ImpliesOperator_Errors()
        {
            var comp = CreateCompilationWithPostconditions(MethodSource("b implies result", "void M(bool b) { }"));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(ConditionLine, ConditionColumn + 10));

            comp = CreateCompilationWithPostconditions(MethodSource("result implies nameof(result) != null", "bool M() => true;"));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_ExpressionHasNoName, "result").WithLocation(ConditionLine, ConditionColumn + 22));

            comp = CreateCompilationWithPostconditions(MethodSource("b implies nameof(result.Length) != null", "string M(bool b) => null;"));
            comp.VerifyDiagnostics(
                Diagnostic(ErrorCode.ERR_SubexpressionNotInNameof, "result").WithLocation(ConditionLine, ConditionColumn + 17));
        }

        #endregion

        #region Contextual keyword table

        [Fact]
        public void ExtensionBlockNames()
        {
            // result is not in the table of contextual keywords, so the marker name of an extension block, which escapes
            // the identifiers that are contextual keywords, does not escape it.
            var source = """
                internal class result { }

                internal static class E
                {
                    extension<T>(result result) where T : result
                    {
                        public void M() { }
                    }
                }
                """;

            var comp = CreateCompilation(source);
            var extension = (SourceNamedTypeSymbol)comp.GetTypeByMetadataName("E").GetTypeMembers().Single();
            var groupingRawName = extension.ComputeExtensionGroupingRawName();
            var markerRawName = extension.ComputeExtensionMarkerRawName();

            Assert.Contains("result", groupingRawName);
            Assert.DoesNotContain("@", groupingRawName);
            Assert.Contains("result result", markerRawName);
            Assert.DoesNotContain("@", markerRawName);
        }

        [Fact]
        public void ExtensionBlockNames_ContextualKeyword()
        {
            // Control case: field is in the table of contextual keywords, so it is escaped in the marker name.
            var source = """
                internal static class E
                {
                    extension(int field)
                    {
                        public void M() { }
                    }
                }
                """;

            var comp = CreateCompilation(source);
            var extension = (SourceNamedTypeSymbol)comp.GetTypeByMetadataName("E").GetTypeMembers().Single();

            Assert.Contains("@field", extension.ComputeExtensionMarkerRawName());
        }

        #endregion
    }
}
