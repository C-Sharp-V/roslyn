// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.CodeAnalysis.CSharp
{
    internal sealed partial class LocalRewriter
    {
        /// <summary>
        /// C#V: the old operator cannot be emitted, as described in C-Sharp-V/Doc/OldOperator-Specification.md. The parser
        /// creates it only in the condition of a postcondition, and a tool inserts it in a method body only to bind the
        /// condition. Lowering runs only during emit, so a compilation that is only bound does not report the error.
        /// </summary>
        public override BoundNode VisitOldOperator(BoundOldOperator node)
        {
            // The error is reported on the keyword, which is what is not allowed.
            var location = node.Syntax is PrefixUnaryExpressionSyntax syntax ? syntax.OperatorToken.GetLocation() : node.Syntax.Location;
            _diagnostics.Add(ErrorCode.ERR_OldKeywordNotAllowed, location);
            return BadExpression(node);
        }
    }
}
