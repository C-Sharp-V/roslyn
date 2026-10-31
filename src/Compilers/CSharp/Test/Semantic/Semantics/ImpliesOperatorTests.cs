// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp.Test.Utilities;
using Microsoft.CodeAnalysis.Test.Utilities;
using Roslyn.Test.Utilities;
using Xunit;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: binding, flow analysis and code generation of the implies operator, as described in
    /// C-Sharp-V/Doc/ImpliesOperator-Specification.md.
    /// </summary>
    public class ImpliesOperatorTests : CSharpTestBase
    {
        #region Evaluation

        [Fact]
        public void Evaluation()
        {
            var source = """
                using System;

                class C
                {
                    static bool F(string name, bool value)
                    {
                        Console.Write(name + " ");
                        return value;
                    }

                    static void Main()
                    {
                        foreach (var a in new[] { false, true })
                        {
                            foreach (var b in new[] { false, true })
                            {
                                Console.WriteLine(F("a", a) implies F("b", b));
                            }
                        }
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: """
                a True
                a True
                a b False
                a b True
                """);
        }

        [Fact]
        public void RightAssociative()
        {
            var source = """
                using System;

                class C
                {
                    static bool F(string name, bool value)
                    {
                        Console.Write(name + " ");
                        return value;
                    }

                    static void Main()
                    {
                        // a implies (b implies c): c is not evaluated when b is false.
                        Console.WriteLine(F("a", true) implies F("b", false) implies F("c", false));

                        // (a implies b) implies c would be false here.
                        Console.WriteLine(F("a", false) implies F("b", false) implies F("c", false));
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: """
                a b True
                a True
                """);
        }

        [Fact]
        public void Precedence()
        {
            var source = """
                using System;

                class C
                {
                    static void Main()
                    {
                        bool? x = null;
                        bool t = true, f = false;

                        Console.Write(x ?? false implies f);
                        Console.Write(" ");
                        Console.Write(t implies x ?? false);
                        Console.Write(" ");
                        Console.Write(f || t implies f && t);
                        Console.Write(" ");
                        Console.Write(f implies f ? "yes" : "no");
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: "True False False yes");
        }

        [Fact]
        public void InStatementsAndExpressions()
        {
            var source = """
                using System;
                using System.Linq;

                class C
                {
                    static bool P(bool a, bool b) => a implies b;

                    static void Main()
                    {
                        bool a = true, b = false;
                        if (a implies b) Console.Write("if ");
                        while (b implies a) { Console.Write("while "); break; }
                        var list = new[] { (1, true), (2, false), (3, true) };
                        Console.Write(string.Join(",", list.Where(x => x.Item1 > 1 implies x.Item2).Select(x => x.Item1)));
                        Console.Write($" {a implies b} {P(false, false)}");
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: "while 1,3 False True");
        }

        #endregion

        #region Operands

        [Fact]
        public void UserDefinedConversionAndOperatorTrue()
        {
            var source = """
                using System;

                class Convertible
                {
                    public bool Value;
                    public static implicit operator bool(Convertible c)
                    {
                        Console.Write("conversion ");
                        return c.Value;
                    }
                }

                class Truth
                {
                    public bool Value;
                    public static bool operator true(Truth t)
                    {
                        Console.Write("true ");
                        return t.Value;
                    }
                    public static bool operator false(Truth t) => !t.Value;
                }

                class C
                {
                    static void Main()
                    {
                        Console.WriteLine(new Convertible { Value = true } implies new Truth { Value = false });
                        Console.WriteLine(new Truth { Value = false } implies new Convertible { Value = false });
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: """
                conversion true False
                true True
                """);
        }

        [Fact]
        public void InvalidOperands()
        {
            var source = """
                class C
                {
                    void M(bool b, bool? nb, int i, string s)
                    {
                        _ = nb implies b;
                        _ = b implies i;
                        _ = s implies b;
                    }
                }
                """;

            CreateCompilation(source).VerifyDiagnostics(
                // (5,13): error CS0266: Cannot implicitly convert type 'bool?' to 'bool'. An explicit conversion exists (are you missing a cast?)
                //         _ = nb implies b;
                Diagnostic(ErrorCode.ERR_NoImplicitConvCast, "nb").WithArguments("bool?", "bool").WithLocation(5, 13),
                // (6,23): error CS0029: Cannot implicitly convert type 'int' to 'bool'
                //         _ = b implies i;
                Diagnostic(ErrorCode.ERR_NoImplicitConv, "i").WithArguments("int", "bool").WithLocation(6, 23),
                // (7,13): error CS0029: Cannot implicitly convert type 'string' to 'bool'
                //         _ = s implies b;
                Diagnostic(ErrorCode.ERR_NoImplicitConv, "s").WithArguments("string", "bool").WithLocation(7, 13));
        }

        [Fact]
        public void NullableBoolWithCoalesce()
        {
            var source = """
                using System;

                class C
                {
                    static void Main()
                    {
                        bool? nb = null;
                        Console.Write(nb ?? false implies false);
                        Console.Write(true implies nb ?? true);
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: "TrueTrue");
        }

        [Fact]
        public void ThrowExpression()
        {
            var source = """
                using System;

                class C
                {
                    void M(bool b, bool? nb)
                    {
                        _ = b implies throw new Exception();
                        _ = (throw new Exception()) implies b;
                        _ = b implies nb ?? throw new Exception();
                    }
                }
                """;

            CreateCompilation(source).VerifyDiagnostics(
                // (7,23): error CS8115: A throw expression is not allowed in this context.
                //         _ = b implies throw new Exception();
                Diagnostic(ErrorCode.ERR_ThrowMisplaced, "throw").WithLocation(7, 23),
                // (8,14): error CS8115: A throw expression is not allowed in this context.
                //         _ = (throw new Exception()) implies b;
                Diagnostic(ErrorCode.ERR_ThrowMisplaced, "throw").WithLocation(8, 14));
        }

        [Fact]
        public void NotAStatement()
        {
            var source = """
                class C
                {
                    void M(bool a, bool b)
                    {
                        a implies b;
                    }
                }
                """;

            // A statement that starts with a type and a name is a declaration, as with Roslyn.
            var comp = CreateCompilation(source);
            Assert.NotEmpty(comp.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        }

        #endregion

        #region Constants

        [Fact]
        public void ConstantExpressions()
        {
            var source = """
                using System;

                class FlagAttribute : Attribute
                {
                    public FlagAttribute(bool value) => Value = value;
                    public bool Value { get; }
                }

                [Flag(true implies false)]
                class C
                {
                    const bool A = true implies false;
                    const bool B = false implies false;
                    const bool D = A implies B;

                    static string Describe(bool value)
                    {
                        switch (value)
                        {
                            case true implies false:
                                return "false";
                            default:
                                return "true";
                        }
                    }

                    static void Main()
                    {
                        var flag = (FlagAttribute)Attribute.GetCustomAttribute(typeof(C), typeof(FlagAttribute));
                        Console.Write($"{A} {B} {D} {flag.Value} {Describe(false)}");
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: "False True True False false");
        }

        [Fact]
        public void ConstantValue()
        {
            var source = """
                class C
                {
                    void M(bool b)
                    {
                        _ = true implies false;
                        _ = false implies b;
                    }
                }
                """;

            var comp = CreateCompilation(source);
            comp.VerifyDiagnostics();

            var tree = comp.SyntaxTrees.Single();
            var model = comp.GetSemanticModel(tree);
            var expressions = tree.GetRoot().DescendantNodes().Where(n => n.IsKind(SyntaxKind.ImpliesExpression)).ToArray();

            Assert.Equal(false, model.GetConstantValue(expressions[0]).Value);
            Assert.False(model.GetConstantValue(expressions[1]).HasValue);
            Assert.Equal(SpecialType.System_Boolean, model.GetTypeInfo(expressions[1]).Type.SpecialType);
        }

        [Fact]
        public void NonConstantOperand()
        {
            var source = """
                class C
                {
                    static bool b;
                    const bool A = b implies true;
                }
                """;

            CreateCompilation(source).VerifyDiagnostics(
                // (3,17): warning CS0169: The field 'C.b' is never used
                //     static bool b;
                Diagnostic(ErrorCode.WRN_UnreferencedField, "b").WithArguments("C.b").WithLocation(3, 17),
                // (4,20): error CS0133: The expression being assigned to 'C.A' must be constant
                //     const bool A = b implies true;
                Diagnostic(ErrorCode.ERR_NotConstantExpression, "b implies true").WithArguments("C.A").WithLocation(4, 20));
        }

        #endregion

        #region Flow analysis

        [Fact]
        public void DefiniteAssignment_PatternVariable()
        {
            var source = """
                using System;

                class C
                {
                    static void M(object o)
                    {
                        Console.Write(o is string s implies s.Length > 0);
                        Console.Write(" ");

                        // When false, the left operand is true, so s is assigned.
                        if (!(o is string t implies t.Length > 0))
                        {
                            Console.Write(t.Length);
                        }
                    }

                    static void Main()
                    {
                        M("");
                        Console.Write(" ");
                        M(1);
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: "False 0 True ");
        }

        [Fact]
        public void DefiniteAssignment_Errors()
        {
            var source = """
                class C
                {
                    static bool Assign(out int x)
                    {
                        x = 0;
                        return true;
                    }

                    void M(object o, bool b)
                    {
                        if (o is string s implies true)
                        {
                            _ = s.Length;
                        }

                        _ = o is string t implies t.Length > 0;
                        _ = t;

                        int i;
                        if (b implies Assign(out i))
                        {
                            _ = i;
                        }

                        int j;
                        if (!(b implies Assign(out j)))
                        {
                            _ = j;
                        }
                    }
                }
                """;

            CreateCompilation(source).VerifyDiagnostics(
                // (13,17): error CS0165: Use of unassigned local variable 's'
                //             _ = s.Length;
                Diagnostic(ErrorCode.ERR_UseDefViolation, "s").WithArguments("s").WithLocation(13, 17),
                // (17,13): error CS0165: Use of unassigned local variable 't'
                //         _ = t;
                Diagnostic(ErrorCode.ERR_UseDefViolation, "t").WithArguments("t").WithLocation(17, 13),
                // (22,17): error CS0165: Use of unassigned local variable 'i'
                //             _ = i;
                Diagnostic(ErrorCode.ERR_UseDefViolation, "i").WithArguments("i").WithLocation(22, 17));
        }

        [Fact]
        public void DefiniteAssignment_ConstantOperand()
        {
            var source = """
                class C
                {
                    void M()
                    {
                        int i;
                        if (false implies i > 0)
                        {
                        }

                        int j;
                        if (true implies j > 0)
                        {
                        }
                    }
                }
                """;

            CreateCompilation(source).VerifyDiagnostics(
                // (11,26): error CS0165: Use of unassigned local variable 'j'
                //         if (true implies j > 0)
                Diagnostic(ErrorCode.ERR_UseDefViolation, "j").WithArguments("j").WithLocation(11, 26));
        }

        [Fact]
        public void NullableAnalysis()
        {
            var source = """
                #nullable enable

                class C
                {
                    void M(string? s)
                    {
                        _ = s is not null implies s.Length > 0;
                        _ = s is null implies s.Length > 0;
                        _ = s != null implies s.Length > 0;
                        if (!(s is not null implies false))
                        {
                            _ = s.Length;
                        }
                    }
                }
                """;

            CreateCompilation(source).VerifyDiagnostics(
                // (8,31): warning CS8602: Dereference of a possibly null reference.
                //         _ = s is null implies s.Length > 0;
                Diagnostic(ErrorCode.WRN_NullReferenceReceiver, "s").WithLocation(8, 31));
        }

        #endregion

        #region Dynamic

        [Fact]
        public void Dynamic()
        {
            var source = """
                using System;

                class C
                {
                    static void Main()
                    {
                        dynamic t = true, f = false, n = null;
                        Console.Write(t implies f);
                        Console.Write(f implies n);
                        try
                        {
                            Console.Write(n implies t);
                        }
                        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
                        {
                            Console.Write(" exception");
                        }

                        var result = t implies t;
                        Console.Write(" " + result.GetType().Name);
                    }
                }
                """;

            var comp = CreateCompilation(source, targetFramework: TargetFramework.StandardAndCSharp, options: TestOptions.ReleaseExe);
            CompileAndVerify(comp, expectedOutput: "FalseTrue exception Boolean");

            var tree = comp.SyntaxTrees.Single();
            var model = comp.GetSemanticModel(tree);
            var declarator = tree.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(d => d.Identifier.Text == "result");
            Assert.Equal(SpecialType.System_Boolean, ((ILocalSymbol)model.GetDeclaredSymbol(declarator)).Type.SpecialType);
        }

        [Fact]
        public void Dynamic_ExpressionTree()
        {
            var source = """
                using System;
                using System.Linq.Expressions;

                class C
                {
                    void M()
                    {
                        Expression<Func<dynamic, bool>> e = d => d implies true;
                    }
                }
                """;

            CreateCompilation(source, targetFramework: TargetFramework.StandardAndCSharp).VerifyDiagnostics(
                // (8,50): error CS1963: An expression tree may not contain a dynamic operation
                //         Expression<Func<dynamic, bool>> e = d => d implies true;
                Diagnostic(ErrorCode.ERR_ExpressionTreeContainsDynamicOperation, "d").WithLocation(8, 50));
        }

        #endregion

        #region Expression trees

        [Fact]
        public void ExpressionTrees()
        {
            var source = """
                using System;
                using System.Linq.Expressions;

                class Convertible
                {
                    public bool Value;
                    public static implicit operator bool(Convertible c) => c.Value;
                }

                class Truth
                {
                    public bool Value;
                    public static bool operator true(Truth t) => t.Value;
                    public static bool operator false(Truth t) => !t.Value;
                }

                class C
                {
                    static void Main()
                    {
                        Expression<Func<bool, bool, bool>> e1 = (a, b) => a implies b;
                        Expression<Func<Convertible, Truth, bool>> e2 = (c, t) => c implies t;
                        Expression<Func<bool>> e3 = () => true implies false;

                        // The text of a Convert node depends on the runtime, so the shape of e2 is described from its nodes.
                        var body = (BinaryExpression)e2.Body;
                        var not = (UnaryExpression)body.Left;
                        var convert = (UnaryExpression)not.Operand;
                        var call = (MethodCallExpression)body.Right;

                        Console.WriteLine(e1);
                        Console.WriteLine($"{body.NodeType} {not.NodeType} {convert.NodeType} {convert.Method.Name} {call.NodeType} {call.Method.Name}");
                        Console.WriteLine(e3);
                        Console.WriteLine(e1.Compile()(true, false));
                        Console.WriteLine(e2.Compile()(new Convertible { Value = false }, new Truth { Value = false }));
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: """
                (a, b) => (Not(a) OrElse b)
                OrElse Not Convert op_Implicit Call op_True
                () => False
                False
                True
                """);
        }

        #endregion

        #region Compatibility

        [Fact]
        public void IdentifierCalledImplies()
        {
            // implies as an identifier keeps its meaning.
            var source = """
                using System;

                class implies
                {
                }

                class C
                {
                    static bool implies(bool x) => !x;

                    static bool Designation(object o, bool b) => o is implies implies && b;

                    static bool Cast(bool implies) => (bool)implies & false;

                    static bool Operands(bool implies) => implies implies implies;

                    static int ForEach()
                    {
                        foreach (var implies in new[] { 1 })
                        {
                            return implies;
                        }

                        return 0;
                    }

                    static string Case(object o)
                    {
                        switch (o)
                        {
                            case implies implies when implies is not null:
                                return "case";
                            default:
                                return "default";
                        }
                    }

                    static int Declaration()
                    {
                        int implies = 2;
                        return implies;
                    }

                    static void Main()
                    {
                        object o = new implies();
                        Console.Write($"{Designation(o, true)} {Cast(true)} {Operands(false)} {ForEach()} {Case(o)} {Declaration()} {implies(false)}");
                    }
                }
                """;

            CompileAndVerify(source, expectedOutput: "True False True 1 case 2 True");
        }

        [Fact]
        public void ExtensionBlockNames()
        {
            // implies is not in the table of contextual keywords, so the marker name of an extension block, which escapes the
            // identifiers that are contextual keywords, does not escape it.
            var source = """
                internal static class E
                {
                    extension(int implies)
                    {
                        public void M() { }
                    }
                }
                """;

            var comp = CreateCompilation(source);
            var extension = (SourceNamedTypeSymbol)comp.GetTypeByMetadataName("E").GetTypeMembers().Single();
            var markerRawName = extension.ComputeExtensionMarkerRawName();

            Assert.Contains("System.Int32 implies", markerRawName);
            Assert.DoesNotContain("@", markerRawName);
        }

        #endregion
    }
}
