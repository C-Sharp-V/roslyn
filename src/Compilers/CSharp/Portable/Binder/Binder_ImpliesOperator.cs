// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable enable

using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.CodeAnalysis.CSharp
{
    internal partial class Binder
    {
        /// <summary>
        /// C#V: binds the implies operator, as described in C-Sharp-V/Doc/ImpliesOperator-Specification.md. Each operand is a
        /// boolean expression, as the condition of an if statement, which handles the conversions, operator true, dynamic
        /// operands and the errors.
        /// </summary>
        private BoundExpression BindImpliesOperator(BinaryExpressionSyntax node, BindingDiagnosticBag diagnostics)
        {
            BoundExpression left = BindBooleanExpression(node.Left, diagnostics);
            BoundExpression right = BindBooleanExpression(node.Right, diagnostics);
            TypeSymbol boolean = GetSpecialType(SpecialType.System_Boolean, diagnostics, node);

            return new BoundImpliesOperator(node, left, right, FoldImpliesOperator(left, right), boolean);
        }

        private static ConstantValue? FoldImpliesOperator(BoundExpression left, BoundExpression right)
        {
            if (left.ConstantValueOpt is { IsBoolean: true } leftValue && right.ConstantValueOpt is { IsBoolean: true } rightValue)
            {
                return ConstantValue.Create(!leftValue.BooleanValue || rightValue.BooleanValue);
            }

            return null;
        }
    }
}
