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
        /// C#V: binds the old operator, as described in C-Sharp-V/Doc/OldOperator-Specification.md. The parser creates it only in
        /// the condition of a postcondition, which the compiler does not bind: a tool inserts the condition in a method body to
        /// bind it. The operand is bound as a value, to its natural type, and the restrictions on what it uses are checked by
        /// the tool.
        /// </summary>
        private BoundExpression BindOldOperator(PrefixUnaryExpressionSyntax node, BindingDiagnosticBag diagnostics)
        {
            BoundExpression operand = BindValue(node.Operand, diagnostics, BindValueKind.RValue);

            // As for the other unary operators, the operand cannot be null, default or new(). A lambda expression or a method
            // group is not converted to its natural delegate type, if any: it has no type either.
            if (operand.IsLiteralNull() || operand.IsLiteralDefaultOrImplicitObjectCreation() || operand.Kind is BoundKind.UnboundLambda or BoundKind.MethodGroup)
            {
                return BindOldOperatorWithoutType(node, operand, diagnostics);
            }

            // A collection expression is reported here, since it has no natural type.
            operand = BindToNaturalType(operand, diagnostics);

            if (operand.Type is not TypeSymbol type)
            {
                return BindOldOperatorWithoutType(node, operand, diagnostics);
            }

            return new BoundOldOperator(node, operand, type);
        }

        private BoundOldOperator BindOldOperatorWithoutType(PrefixUnaryExpressionSyntax node, BoundExpression operand, BindingDiagnosticBag diagnostics)
        {
            Error(diagnostics, ErrorCode.ERR_BadOpOnNullOrDefaultOrNew, node, SyntaxFacts.GetText(SyntaxKind.OldKeyword), operand.Display);
            return new BoundOldOperator(node, BindToTypeForErrorRecovery(operand), CreateErrorType(), hasErrors: true);
        }

        /// <summary>
        /// C#V: the parser creates the result keyword only in the condition of a postcondition. A tool that inserts the
        /// condition in a method body to bind it replaces the keyword with the returned value, as described in
        /// C-Sharp-V/Doc/OldOperator-Specification.md. A keyword left in the method body is reported as an unknown name.
        /// </summary>
        private BoundExpression BindResultExpression(ResultExpressionSyntax node, BindingDiagnosticBag diagnostics)
        {
            Error(diagnostics, ErrorCode.ERR_NameNotInContext, node, SyntaxFacts.GetText(SyntaxKind.ResultKeyword));
            return BadExpression(node);
        }
    }
}
