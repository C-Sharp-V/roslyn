// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace Microsoft.CodeAnalysis.CSharp
{
    internal sealed partial class LocalRewriter
    {
        /// <summary>
        /// C#V: rewrites <c>A implies B</c> as <c>!A || B</c>, as described in C-Sharp-V/Doc/ImpliesOperator-Specification.md.
        /// Both operands are already converted to bool. In a lambda converted to an expression tree, the result becomes
        /// <c>OrElse(Not(A), B)</c>, and a call to operator true in an operand becomes a <c>Call</c> node.
        /// </summary>
        public override BoundNode VisitImpliesOperator(BoundImpliesOperator node)
        {
            BoundExpression loweredLeft = VisitExpression(node.Left);
            BoundExpression loweredRight = VisitExpression(node.Right);

            BoundExpression negatedLeft = MakeUnaryOperator(UnaryOperatorKind.BoolLogicalNegation, node.Left.Syntax, method: null, constrainedToTypeOpt: null, loweredLeft, node.Type);
            return MakeBinaryOperator(node.Syntax, BinaryOperatorKind.LogicalBoolOr, negatedLeft, loweredRight, node.Type, method: null, constrainedToTypeOpt: null);
        }
    }
}
