// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable enable

using System.Diagnostics.CodeAnalysis;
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
        /// C#V: checks the use of the <c>result</c> keyword and of the <c>old</c> operator in the conditions of postconditions, as
        /// described in C-Sharp-V/Doc/ResultKeyword-Specification.md and C-Sharp-V/Doc/OldOperator-Specification.md.
        /// </summary>
        private partial class DocumentationCommentWalker
        {
            private const string PostconditionElementName = "postcondition";
            private const string ConditionAttributeName = "condition";
            private const string AccessorAttributeName = "accessor";
            private const string GetAccessorValue = "get";
            private const string SetAccessorValue = "set";

            private void CheckPostconditionCondition(SyntaxNode element)
            {
                if (!TryGetPostconditionAttributes(element, out var attribute, out var accessorAttribute))
                {
                    return;
                }

                if (!TryGetReturnValue(accessorAttribute, out var hasReturnValue))
                {
                    return;
                }

                var sourceSpans = ArrayBuilder<TextSpan>.GetInstance();
                var condition = DecodeAttributeValue(attribute, sourceSpans);
                var expression = SyntaxFactory.ParsePostconditionCondition(condition, attribute.SyntaxTree.Options);

                // A condition with a syntax error is not checked: the C#V analyzer reports it.
                if (!expression.GetDiagnostics().Any(static d => d.Severity == DiagnosticSeverity.Error))
                {
                    Binder? binder = null;

                    foreach (var node in expression.DescendantNodesAndSelf())
                    {
                        var code = node switch
                        {
                            ResultExpressionSyntax result => GetResultError(result, hasReturnValue, attribute, ref binder),
                            PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.OldExpression } old => GetOldError(old, attribute, ref binder),
                            _ => null,
                        };

                        if (code is ErrorCode errorCode)
                        {
                            var span = TextSpan.FromBounds(sourceSpans[node.SpanStart].Start, sourceSpans[node.Span.End - 1].End);
                            var location = new SourceLocation(attribute.SyntaxTree, span);
                            object[] arguments = errorCode == ErrorCode.ERR_NameNotInContext ? [SyntaxFacts.GetText(SyntaxKind.ResultKeyword)] : [];
                            _diagnostics.Add(errorCode, location, arguments);
                        }
                    }
                }

                sourceSpans.Free();
            }

            /// <summary>
            /// Returns whether the postcondition is checked against the documented member, as the C#V analyzer supports it, and
            /// whether the code it applies to has a return value.
            /// </summary>
            private bool TryGetReturnValue(XmlTextAttributeSyntax? accessorAttribute, out bool hasReturnValue)
            {
                switch (_memberSymbol)
                {
                    case MethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation } method:
                        hasReturnValue = HasReturnValue(method);
                        return true;

                    case PropertySymbol property:
                        return TryGetAccessorReturnValue(property, accessorAttribute, out hasReturnValue);

                    // The comment of a primary constructor is the comment of its type, which is checked when the type is
                    // visited, so that a postcondition is reported once, whatever part of a partial type it is written on.
                    case SynthesizedPrimaryConstructor:
                        hasReturnValue = false;
                        return false;

                    // A static constructor has the kind MethodKind.StaticConstructor.
                    case MethodSymbol { MethodKind: MethodKind.Constructor }:
                    case SourceMemberContainerTypeSymbol { HasPrimaryConstructor: true }:
                        hasReturnValue = false;
                        return true;

                    default:
                        hasReturnValue = false;
                        return false;
                }
            }

            /// <summary>
            /// Returns whether the postcondition of a property or an indexer is checked, and whether the accessors it applies
            /// to have a return value. Without the <c>accessor</c> attribute, it applies to every accessor, and <c>result</c>
            /// is valid only if all of them have a return value. An invalid <c>accessor</c> attribute, which the C#V analyzer
            /// reports, makes the postcondition apply to no accessor.
            /// </summary>
            private bool TryGetAccessorReturnValue(PropertySymbol property, XmlTextAttributeSyntax? accessorAttribute, out bool hasReturnValue)
            {
                hasReturnValue = false;

                // The set method of a property is its set or init accessor.
                var getMethod = property.GetMethod;
                var setMethod = property.SetMethod;

                switch (accessorAttribute is null ? null : GetAttributeValue(accessorAttribute))
                {
                    case null:
                        hasReturnValue = setMethod is null && getMethod is not null && HasReturnValue(getMethod);
                        return true;

                    case GetAccessorValue when getMethod is not null:
                        hasReturnValue = HasReturnValue(getMethod);
                        return true;

                    case SetAccessorValue when setMethod is not null:
                        return true;

                    default:
                        return false;
                }
            }

            /// <summary>
            /// Returns the value of an attribute with its XML entities decoded, as the C#V analyzer reads it.
            /// </summary>
            private static string GetAttributeValue(XmlTextAttributeSyntax attribute)
            {
                var builder = PooledStringBuilder.GetInstance();

                foreach (var token in attribute.TextTokens)
                {
                    builder.Builder.Append(token.ValueText);
                }

                return builder.ToStringAndFree();
            }

            /// <summary>
            /// Returns the first <c>condition</c> and <c>accessor</c> attributes of a <c>postcondition</c> element, as the C#V
            /// analyzer does, if the element is a postcondition with a <c>condition</c> attribute.
            /// </summary>
            private static bool TryGetPostconditionAttributes(
                SyntaxNode element,
                [NotNullWhen(true)] out XmlTextAttributeSyntax? conditionAttribute,
                out XmlTextAttributeSyntax? accessorAttribute)
            {
                conditionAttribute = null;
                accessorAttribute = null;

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
                    return false;
                }

                if (name.Prefix != null || name.LocalName.ValueText != PostconditionElementName)
                {
                    return false;
                }

                foreach (var attribute in attributes)
                {
                    if (attribute.Name.Prefix != null || attribute is not XmlTextAttributeSyntax textAttribute)
                    {
                        continue;
                    }

                    switch (attribute.Name.LocalName.ValueText)
                    {
                        case ConditionAttributeName:
                            conditionAttribute ??= textAttribute;
                            break;

                        case AccessorAttributeName:
                            accessorAttribute ??= textAttribute;
                            break;
                    }
                }

                return conditionAttribute is not null;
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
                // The returned value does not exist on entry, as described in C-Sharp-V/Doc/OldOperator-Specification.md.
                if (!hasReturnValue || IsInOldOperand(result))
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

                if (!IsNameofOperatorArgument(argument, attribute, ref binder))
                {
                    return null;
                }

                return argument == result ? ErrorCode.ERR_ExpressionHasNoName : ErrorCode.ERR_SubexpressionNotInNameof;
            }

            /// <summary>
            /// C#V: an old value has no name, as described in C-Sharp-V/Doc/OldOperator-Specification.md: <c>nameof(old e)</c>
            /// is an error.
            /// </summary>
            private ErrorCode? GetOldError(PrefixUnaryExpressionSyntax old, XmlTextAttributeSyntax attribute, ref Binder? binder)
            {
                return IsNameofOperatorArgument(old, attribute, ref binder) ? ErrorCode.ERR_ExpressionHasNoName : null;
            }

            private static bool IsInOldOperand(SyntaxNode node)
            {
                return node.Ancestors().Any(static a => a.IsKind(SyntaxKind.OldExpression));
            }

            /// <summary>
            /// Returns whether the expression is the argument of the <c>nameof</c> operator. As with the standard rules, a method
            /// called nameof in scope makes it an ordinary call.
            /// </summary>
            private bool IsNameofOperatorArgument(ExpressionSyntax argument, XmlTextAttributeSyntax attribute, ref Binder? binder)
            {
                if (argument.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } } ||
                    !invocation.MayBeNameofOperator())
                {
                    return false;
                }

                binder ??= _compilation.GetBinderFactory(attribute.SyntaxTree).GetBinder(attribute, attribute.SpanStart);
                return !binder.InvocableNameofInScope();
            }
        }
    }
}
