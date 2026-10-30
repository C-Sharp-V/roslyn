// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable enable

using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.PooledObjects;
using Microsoft.CodeAnalysis.Text;

namespace Microsoft.CodeAnalysis.CSharp
{
    internal partial class DocumentationCommentCompiler
    {
        /// <summary>
        /// C#V: checks the use of the <c>result</c> keyword in the conditions of postconditions, as described in
        /// C-Sharp-V/Doc/ResultKeyword-Specification.md.
        /// </summary>
        private partial class DocumentationCommentWalker
        {
            private const string PostconditionElementName = "postcondition";
            private const string ConditionAttributeName = "condition";

            private void CheckPostconditionCondition(SyntaxNode element)
            {
                // Like the C#V analyzer, only methods support postconditions.
                if (_memberSymbol is not MethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation } method)
                {
                    return;
                }

                if (GetConditionAttribute(element) is not { } attribute)
                {
                    return;
                }

                var sourceSpans = ArrayBuilder<TextSpan>.GetInstance();
                var condition = DecodeAttributeValue(attribute, sourceSpans);
                var expression = SyntaxFactory.ParsePostconditionCondition(condition, attribute.SyntaxTree.Options);

                // A condition with a syntax error is not checked: the C#V analyzer reports it.
                if (!expression.GetDiagnostics().Any(static d => d.Severity == DiagnosticSeverity.Error))
                {
                    var hasReturnValue = HasReturnValue(method);
                    Binder? binder = null;

                    foreach (var result in expression.DescendantNodesAndSelf().OfType<ResultExpressionSyntax>())
                    {
                        if (GetResultError(result, hasReturnValue, attribute, ref binder) is ErrorCode code)
                        {
                            var span = TextSpan.FromBounds(sourceSpans[result.SpanStart].Start, sourceSpans[result.Span.End - 1].End);
                            var location = new SourceLocation(attribute.SyntaxTree, span);
                            object[] arguments = code == ErrorCode.ERR_NameNotInContext ? [SyntaxFacts.GetText(SyntaxKind.ResultKeyword)] : [];
                            _diagnostics.Add(code, location, arguments);
                        }
                    }
                }

                sourceSpans.Free();
            }

            /// <summary>
            /// Returns the first <c>condition</c> attribute of a <c>postcondition</c> element, as the C#V analyzer does.
            /// </summary>
            private static XmlTextAttributeSyntax? GetConditionAttribute(SyntaxNode element)
            {
                XmlNameSyntax name;
                SyntaxList<XmlAttributeSyntax> attributes;

                if (element is XmlElementStartTagSyntax startTag)
                {
                    name = startTag.Name;
                    attributes = startTag.Attributes;
                }
                else if (element is XmlEmptyElementSyntax emptyElement)
                {
                    name = emptyElement.Name;
                    attributes = emptyElement.Attributes;
                }
                else
                {
                    return null;
                }

                if (name.Prefix != null || name.LocalName.ValueText != PostconditionElementName)
                {
                    return null;
                }

                foreach (var attribute in attributes)
                {
                    if (attribute.Name.Prefix == null && attribute.Name.LocalName.ValueText == ConditionAttributeName)
                    {
                        return attribute as XmlTextAttributeSyntax;
                    }
                }

                return null;
            }

            /// <summary>
            /// Returns the value of the attribute with its XML entities decoded, and adds to <paramref name="sourceSpans"/>
            /// the span in the source of each character of that value.
            /// </summary>
            private static string DecodeAttributeValue(XmlTextAttributeSyntax attribute, ArrayBuilder<TextSpan> sourceSpans)
            {
                var builder = PooledStringBuilder.GetInstance();

                foreach (var token in attribute.TextTokens)
                {
                    var valueText = token.ValueText;
                    var isCopiedAsWritten = valueText == token.Text;

                    // The characters of an entity, such as &amp;, all come from the whole entity.
                    for (var i = 0; i < valueText.Length; i++)
                    {
                        sourceSpans.Add(isCopiedAsWritten ? new TextSpan(token.SpanStart + i, 1) : token.Span);
                    }

                    builder.Builder.Append(valueText);
                }

                return builder.ToStringAndFree();
            }

            private bool HasReturnValue(MethodSymbol method)
            {
                // The async modifier does not matter: the declared return type does.
                return !method.ReturnsVoid &&
                    !IsWellKnownType(method.ReturnType, WellKnownType.System_Threading_Tasks_Task) &&
                    !IsWellKnownType(method.ReturnType, WellKnownType.System_Threading_Tasks_ValueTask);
            }

            private bool IsWellKnownType(TypeSymbol type, WellKnownType wellKnownType)
            {
                return type.Equals(_compilation.GetWellKnownType(wellKnownType), TypeCompareKind.ConsiderEverything);
            }

            private ErrorCode? GetResultError(ResultExpressionSyntax result, bool hasReturnValue, XmlTextAttributeSyntax attribute, ref Binder? binder)
            {
                if (!hasReturnValue)
                {
                    return ErrorCode.ERR_NameNotInContext;
                }

                // The return value has no name: result is an error in the argument of nameof, alone or as the left part of a
                // member access, as field is.
                ExpressionSyntax argument = result;
                while (argument.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Expression == argument)
                {
                    argument = memberAccess;
                }

                if (argument.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } } ||
                    !invocation.MayBeNameofOperator())
                {
                    return null;
                }

                // As with the standard rules, a method called nameof in scope makes it an ordinary call.
                binder ??= _compilation.GetBinderFactory(attribute.SyntaxTree).GetBinder(attribute, attribute.SpanStart);
                if (binder.InvocableNameofInScope())
                {
                    return null;
                }

                return argument == result ? ErrorCode.ERR_ExpressionHasNoName : ErrorCode.ERR_SubexpressionNotInNameof;
            }
        }
    }
}
