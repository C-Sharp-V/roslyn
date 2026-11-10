// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp.Test.Utilities;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Test.Utilities;
using Roslyn.Test.Utilities;
using Xunit;

namespace Microsoft.CodeAnalysis.CSharp.UnitTests
{
    /// <summary>
    /// C#V: binding, flow analysis, operations and emit of the old operator, where a tool inserts the condition of a
    /// postcondition in a method body, as described in C-Sharp-V/Doc/OldOperator-Specification.md.
    /// </summary>
    public class OldOperatorBindingTests : CSharpTestBase
    {
        private const string Placeholder = "CONDITION";

        private static readonly CSharpParseOptions PostconditionOptions =
            TestOptions.Regular.WithFeatures([new KeyValuePair<string, string>("csharpv-postcondition", "true")]);

        /// <summary>
        /// Parses the condition as a tool does, with the csharpv-postcondition feature, and inserts it as a node in place of the
        /// identifier CONDITION in the source.
        /// </summary>
        private static CSharpCompilation CreateCompilationWithCondition(string source, string condition, CSharpCompilationOptions options = null)
        {
            var tree = SyntaxFactory.ParseSyntaxTree(source, TestOptions.Regular);
            var placeholder = tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.ValueText == Placeholder);

            var expression = SyntaxFactory.ParseExpression(condition, options: PostconditionOptions);
            Assert.Empty(expression.GetDiagnostics());

            var root = tree.GetRoot().ReplaceNode(placeholder, expression.WithTriviaFrom(placeholder));
            var newTree = tree.WithRootAndOptions(root, tree.Options);
            return CreateCompilation(newTree, options: options ?? TestOptions.DebugDll, targetFramework: TargetFramework.NetCoreApp);
        }

        private static PrefixUnaryExpressionSyntax GetOldExpression(CSharpCompilation comp, int index = 0)
        {
            var tree = comp.SyntaxTrees.Single();
            return tree.GetRoot().DescendantNodes().OfType<PrefixUnaryExpressionSyntax>().Where(n => n.IsKind(SyntaxKind.OldExpression)).ElementAt(index);
        }

        private const string CountSource = """
            internal class C
            {
                public int Count { get; set; }

                public bool M()
                {
                    return CONDITION;
                }
            }
            """;

        #region Binding

        [Fact]
        public void TypeOfOperand()
        {
            var comp = CreateCompilationWithCondition(CountSource, "Count == old Count + 1");
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            var old = GetOldExpression(comp);
            var typeInfo = model.GetTypeInfo(old);
            Assert.Equal(SpecialType.System_Int32, typeInfo.Type.SpecialType);
            Assert.Equal(SpecialType.System_Int32, typeInfo.ConvertedType.SpecialType);
            Assert.Equal("System.Int32 C.Count { get; set; }", model.GetSymbolInfo(old.Operand).Symbol.ToTestDisplayString());
            Assert.Null(model.GetSymbolInfo(old).Symbol);
            Assert.False(model.GetConstantValue(old).HasValue);
        }

        [Theory]
        [InlineData("(old Items).Count == Items.Count", "System.Collections.Generic.List<System.Int32>")]
        [InlineData("old Items.Count == Items.Count", "System.Int32")]
        [InlineData("old (Items.Count + 1) > 0", "System.Int32")]
        [InlineData("old Name?.Length == 0", "System.Int32?")]
        [InlineData("old this != null", "C")]
        [InlineData("old 5 == 5", "System.Int32")]
        [InlineData("old (old Count) == 0", "System.Int32")]
        [InlineData("old GetRef() == 0", "System.Int32")]
        [InlineData("old D != null", "dynamic")]
        public void OperandTypes(string condition, string expectedType)
        {
            var source = """
                internal class C
                {
                    public int Count { get; set; }
                    public System.Collections.Generic.List<int> Items { get; } = [];
                    public string Name { get; set; }
                    public dynamic D { get; set; }
                    private int field;

                    public ref int GetRef() => ref field;

                    public bool M()
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, condition);
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            Assert.Equal(expectedType, model.GetTypeInfo(GetOldExpression(comp)).Type.ToTestDisplayString());
        }

        [Theory]
        [InlineData("old null == null", "old null", "<null>")]
        [InlineData("old default == 0", "old default", "default")]
        [InlineData("old new() == null", "old new()", "new()")]
        public void OperandWithoutType_NullDefaultNew(string condition, string oldExpression, string operand)
        {
            var comp = CreateCompilationWithCondition(CountSource, condition);
            comp.VerifyDiagnostics(
                // (7,16): error CS8310: Operator 'old' cannot be applied to operand '<null>'
                Diagnostic(ErrorCode.ERR_BadOpOnNullOrDefaultOrNew, oldExpression).WithArguments("old", operand).WithLocation(7, 16));
        }

        [Theory]
        [InlineData("old (x => x) != null", "old (x => x)")]
        [InlineData("old ((int x) => x) != null", "old ((int x) => x)")]
        public void OperandWithoutType_Lambda(string condition, string oldExpression)
        {
            // A lambda expression is not converted to its natural delegate type, if any.
            var comp = CreateCompilationWithCondition(CountSource, condition);
            comp.VerifyDiagnostics(
                // (7,16): error CS8310: Operator 'old' cannot be applied to operand 'lambda expression'
                Diagnostic(ErrorCode.ERR_BadOpOnNullOrDefaultOrNew, oldExpression).WithArguments("old", "lambda expression").WithLocation(7, 16));
        }

        [Fact]
        public void OperandWithoutType_CollectionExpression()
        {
            var comp = CreateCompilationWithCondition(CountSource, "old [1, 2] != null");
            comp.VerifyDiagnostics(
                // (7,20): error CS9176: There is no target type for the collection expression.
                Diagnostic(ErrorCode.ERR_CollectionExpressionNoTargetType, "[1, 2]").WithLocation(7, 20));
        }

        [Fact]
        public void OperandWithoutType_MethodGroup()
        {
            var source = """
                internal class C
                {
                    public void F() { }
                    public void F(int x) { }

                    public bool M()
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old F != null");
            comp.VerifyDiagnostics(
                // (8,16): error CS8310: Operator 'old' cannot be applied to operand 'method group'
                Diagnostic(ErrorCode.ERR_BadOpOnNullOrDefaultOrNew, "old F").WithArguments("old", "method group").WithLocation(8, 16));
        }

        [Fact]
        public void NotAVariable()
        {
            var source = """
                internal class C
                {
                    public int Count { get; set; }
                    private int field = 1;

                    public void M()
                    {
                        CONDITION;
                    }

                    private static void F(ref int x) { }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "F(ref old field)");
            comp.VerifyDiagnostics(
                // (8,15): error CS1510: A ref or out value must be an assignable variable
                Diagnostic(ErrorCode.ERR_RefLvalueExpected, "old field").WithLocation(8, 15));

            comp = CreateCompilationWithCondition(source, "(old field) = 1");
            comp.VerifyDiagnostics(
                // (8,10): error CS0131: The left-hand side of an assignment must be a variable, property or indexer
                Diagnostic(ErrorCode.ERR_AssgLvalueExpected, "old field").WithLocation(8, 10));
        }

        [Fact]
        public void NameOf()
        {
            var comp = CreateCompilationWithCondition(CountSource, "nameof(old Count) != null");
            comp.VerifyDiagnostics(
                // (7,23): error CS8081: Expression does not have a name.
                Diagnostic(ErrorCode.ERR_ExpressionHasNoName, "old Count").WithLocation(7, 23));
        }

        [Fact]
        public void ResultKeywordLeftInMethodBody()
        {
            // The tool replaces the result keyword with the returned value: a keyword left in the method body is reported.
            var comp = CreateCompilationWithCondition(CountSource, "result == old Count");
            comp.VerifyDiagnostics(
                // (7,16): error CS0103: The name 'result' does not exist in the current context
                Diagnostic(ErrorCode.ERR_NameNotInContext, "result").WithArguments("result").WithLocation(7, 16));
        }

        [Fact]
        public void EscapedIdentifier()
        {
            var source = """
                internal class C
                {
                    public bool M(int old)
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old @old == @old");
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            Assert.Equal("System.Int32 old", model.GetSymbolInfo(GetOldExpression(comp).Operand).Symbol.ToTestDisplayString());
        }

        #endregion

        #region Flow analysis

        [Fact]
        public void OutParameter()
        {
            // The operand is visited as any operand: an out parameter is not assigned at the beginning of the method body.
            var source = """
                internal class C
                {
                    public bool M(out int value)
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old value == 0");
            comp.VerifyDiagnostics(
                // (5,20): error CS0269: Use of unassigned out parameter 'value'
                Diagnostic(ErrorCode.ERR_UseDefViolationOut, "value").WithArguments("value").WithLocation(5, 20),
                // (5,9): error CS0177: The out parameter 'value' must be assigned to before control leaves the current method
                Diagnostic(ErrorCode.ERR_ParamUnassigned, "return old value == 0;").WithArguments("value").WithLocation(5, 9));
        }

        [Fact]
        public void DefiniteAssignmentInOperand()
        {
            var source = """
                internal class C
                {
                    public object X { get; set; }

                    public bool M()
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old (X is int n ? n : 0) == 0");
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void NullableState()
        {
            var source = """
                #nullable enable
                internal class C
                {
                    public string? Name { get; set; }

                    public bool M()
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old Name.Length > 0 || (old Name!).Length > 0");
            comp.VerifyDiagnostics(
                // (8,20): warning CS8602: Dereference of a possibly null reference.
                Diagnostic(ErrorCode.WRN_NullReferenceReceiver, "Name").WithLocation(8, 20));

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            Assert.Equal(CodeAnalysis.NullableFlowState.NotNull, model.GetTypeInfo(GetOldExpression(comp, 1)).Nullability.FlowState);
        }

        [Fact]
        public void NullableState_MaybeNull()
        {
            var source = """
                #nullable enable
                internal class C
                {
                    public string? Name { get; set; }

                    public bool M()
                    {
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old Name != null");
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            Assert.Equal(CodeAnalysis.NullableFlowState.MaybeNull, model.GetTypeInfo(GetOldExpression(comp)).Nullability.FlowState);
        }

        [Fact]
        public void RefStructOperand()
        {
            var source = """
                internal class C
                {
                    public System.Span<int> M(System.Span<int> span)
                    {
                        return CONDITION;
                    }
                }
                """;

            // The old value of a parameter can escape, as the parameter itself.
            var comp = CreateCompilationWithCondition(source, "old span");
            comp.VerifyDiagnostics();
        }

        [Fact]
        public void RefStructOperand_Escape()
        {
            var source = """
                internal class C
                {
                    public System.Span<int> M()
                    {
                        System.Span<int> local = stackalloc int[1];
                        return CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old local");
            comp.VerifyDiagnostics(
                // (6,16): error CS8352: Cannot use variable 'local' in this context because it may expose referenced variables outside of their declaration scope
                Diagnostic(ErrorCode.ERR_EscapeVariable, "old local").WithArguments("local").WithLocation(6, 16));
        }

        #endregion

        #region Operations

        [Fact]
        public void Operation()
        {
            var comp = CreateCompilationWithCondition(CountSource, "Count == old Count + 1");
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            var operation = Assert.IsAssignableFrom<IUnaryOperation>(model.GetOperation(GetOldExpression(comp)));
            Assert.Equal(Microsoft.CodeAnalysis.Operations.UnaryOperatorKind.Old, operation.OperatorKind);
            Assert.Equal(0x100, (int)operation.OperatorKind);
            Assert.Equal(OperationKind.Unary, operation.Kind);
            Assert.Equal(SpecialType.System_Int32, operation.Type.SpecialType);
            Assert.Null(operation.OperatorMethod);
            Assert.Null(operation.ConstrainedToType);
            Assert.False(operation.IsLifted);
            Assert.False(operation.IsChecked);
            Assert.False(operation.IsImplicit);
            Assert.False(operation.ConstantValue.HasValue);

            var operand = Assert.IsAssignableFrom<IPropertyReferenceOperation>(operation.Operand);
            Assert.Equal("Count", operand.Property.Name);
            Assert.Same(operation, operand.Parent);
            Assert.IsAssignableFrom<IBinaryOperation>(operation.Parent);
        }

        [Fact]
        public void OperationTree()
        {
            var comp = CreateCompilationWithCondition(CountSource, "old Count == 0");
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            var operation = model.GetOperation(GetOldExpression(comp));

            OperationTreeVerifier.Verify("""
                IUnaryOperation (UnaryOperatorKind.Old) (OperationKind.Unary, Type: System.Int32) (Syntax: 'old Count')
                  Operand:
                    IPropertyReferenceOperation: System.Int32 C.Count { get; set; } (OperationKind.PropertyReference, Type: System.Int32) (Syntax: 'Count')
                      Instance Receiver:
                        IInstanceReferenceOperation (ReferenceKind: ContainingTypeInstance) (OperationKind.InstanceReference, Type: C, IsImplicit) (Syntax: 'Count')
                """, OperationTreeVerifier.GetOperationTree(comp, operation));
        }

        [Fact]
        public void ControlFlowGraph()
        {
            var comp = CreateCompilationWithCondition(CountSource, "Count == old Count + 1");
            comp.VerifyDiagnostics();

            var model = comp.GetSemanticModel(comp.SyntaxTrees.Single());
            var method = comp.SyntaxTrees.Single().GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
            var body = Assert.IsAssignableFrom<IMethodBodyOperation>(model.GetOperation(method));
            var graph = CodeAnalysis.FlowAnalysis.ControlFlowGraph.Create(body);

            var operations = graph.Blocks.SelectMany(b => b.Operations.Append(b.BranchValue)).Where(o => o is not null);
            var old = operations.SelectMany(o => o.DescendantsAndSelf()).OfType<IUnaryOperation>().Single();
            Assert.Equal(Microsoft.CodeAnalysis.Operations.UnaryOperatorKind.Old, old.OperatorKind);
            Assert.IsAssignableFrom<IPropertyReferenceOperation>(old.Operand);
        }

        #endregion

        #region Emit

        [Fact]
        public void Emit()
        {
            // The compilation binds without error, but cannot be emitted.
            var comp = CreateCompilationWithCondition(CountSource, "Count == old Count + 1");
            comp.VerifyDiagnostics();

            using var stream = new MemoryStream();
            var result = comp.Emit(stream);
            Assert.False(result.Success);
            result.Diagnostics.Verify(
                // (7,25): error CS7900: Keyword 'old' is not allowed outside the condition of a postcondition
                Diagnostic(ErrorCode.ERR_OldKeywordNotAllowed, "old").WithLocation(7, 25));
        }

        [Fact]
        public void Emit_InLambda()
        {
            var source = """
                internal class C
                {
                    public int Count { get; set; }

                    public System.Func<bool> M()
                    {
                        return () => CONDITION;
                    }
                }
                """;

            var comp = CreateCompilationWithCondition(source, "old Count == 0");
            comp.VerifyDiagnostics();

            comp.VerifyEmitDiagnostics(
                // (7,22): error CS7900: Keyword 'old' is not allowed outside the condition of a postcondition
                Diagnostic(ErrorCode.ERR_OldKeywordNotAllowed, "old").WithLocation(7, 22));
        }

        #endregion
    }
}
