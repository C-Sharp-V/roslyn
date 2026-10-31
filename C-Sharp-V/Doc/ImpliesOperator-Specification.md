# `implies` Operator - Specification

This is the specification document for the `implies` operator, a C#V extension to the Roslyn compiler.

## Summary

This section is informative only and provides context.

In C#V, preconditions and postconditions describe code contracts for methods, using boolean expressions. Using the `implies` operator is a convenient shortcut that reads better in the context of contracts.

For example, a postcondition for `Version.TryParse` could be `result is false || version is not null`, but reads better as `result is true implies version is not null`. This is, admittedly, a matter of taste, but this operator is deemed convenient enough in contracts that other languages (Dafny, Eiffel) have introduced it.

Since C#V is an extension of the C# Roslyn compiler dedicated to code verification, it is natural, and inexpensive, to provide this operator as well.

## Detailed Design

There is a new keyword, `implies`, and a new binary operator, `A implies B`, that can be used in any expression, with the precedence given in [Syntax](#syntax). The value of `A implies B` is defined as `(A) ? ((B) ? true : false) : true`, or more simply but less rigorously `!A || B`.

The `implies` keyword does not depend on the language version: it is available whatever the value of `LangVersion`.

Example:

```cs
/// <summary>
/// Parses a version number.
/// </summary>
/// <param name="text">The text to parse.</param>
/// <param name="version">The parsed version.</param>
/// <postcondition condition="result is true implies version is not null">
/// The parsed version is available when parsing succeeds.
/// </postcondition>
public static bool TryParseVersion(string? text, out Version? version)
    => Version.TryParse(text, out version);
```

Note: the example above is taken from a real method, where the parameter `version` also has the attribute `[NotNullWhen(true)]`. The attribute is left out of the example because it states the same fact as the postcondition. In real code it is still needed, because the nullable analysis of callers reads the attribute, not the postcondition.

The keyword is case-sensitive: `Implies` with an upper case `I` is different from `implies`.

`implies` is a contextual keyword: it is the operator only where a binary operator can appear, and an identifier everywhere else (see [Keyword or identifier](#keyword-or-identifier)). This is not a breaking change: code that is valid with the Roslyn compiler keeps its meaning with the C#V compiler, including code where `implies` is the name of a field, a local variable, or any other symbol. `@implies` is always an identifier.

## Syntax

The grammar of the conditional operator ([§12.21][conditional-operator]) changes as follows: its condition is an `implies_expression` instead of a `null_coalescing_expression`.

```ANTLR
conditional_expression
    : implies_expression
    | implies_expression '?' expression ':' expression
    | implies_expression '?' 'ref' variable_reference ':' 'ref' variable_reference
    ;

implies_expression
    : null_coalescing_expression
    | null_coalescing_expression 'implies' implies_expression
    ;
```

`implies` has lower precedence than `??`, and therefore than `||`, and higher precedence than `?:`. It is right-associative. For example:
- `a implies b implies c` means `a implies (b implies c)`.
- `a || b implies c && d` means `(a || b) implies (c && d)`.
- `x?.IsValid ?? false implies y` means `(x?.IsValid ?? false) implies y`, and `y implies x?.IsValid ?? false` means `y implies (x?.IsValid ?? false)`.
- `a implies b ? x : y` means `(a implies b) ? x : y`.

Other languages with this operator, such as Dafny and Eiffel, also give it lower precedence than their logical or. They have no `??` operator. In C#, putting `implies` below `??` lets the `??` operator convert a `bool?` operand on either side without parentheses.

### Keyword or identifier

`implies` is the operator only when it follows a complete operand, at a position where a binary operator can appear. Everywhere else, including at the start of an operand, it is an identifier. For example, if `implies` is a local variable of type `bool`, `implies implies implies` is valid and means `(implies) implies (implies)`.

Local declarations, such as `T implies = x;` or the declarations of `using` and `for` statements, are not affected: the parser recognizes them as declarations before it parses any expression.

In C# without this operator, an identifier can otherwise directly follow a complete expression in two cases:
- It is the name of a variable being declared: the designation of a pattern, as in `x is T implies`, or a declaration in a tuple, an `out` argument, a `foreach` statement, or a query.
- It is the operand of a cast, after a parenthesized expression that can be a type: `(T)implies` is a cast of the variable `implies`, and `(a) implies b` would be read the same way.

In these positions, the token that follows `implies` decides, as it does for the pattern combinators `and` and `or`:
- If it is `)`, `]`, `}`, `,`, `;`, `?`, `:` or `=`, or any other token that cannot start an expression, `implies` is an identifier.
- If it is the token of a binary operator, `implies` is an identifier, even if the token can also start an expression as a unary operator, as `-`, `+`, `&` and `*` can. For example, `x is T implies & y` keeps its meaning `(x is T implies) & y`, and `(T)implies - b` keeps its meaning `((T)implies) - b`. The combinators `and` and `or` follow the same rule, as in `e is int and && true`, which declares a variable `and`. A `.` is treated the same way, since it cannot start an expression except as part of a range operator.
- In a pattern, if it is `and` or `or`, `implies` is the name of the variable, and the combinator continues the pattern, as in `x is T implies and not null`.
- In a `case` label of a `switch` statement or in an arm of a `switch` expression, if it is `when`, `implies` is the name of the variable, and `when` starts the `when` clause.
- Otherwise, the token can start an expression, and `implies` is the operator. For example, `(a) implies b` means `(a) implies b`, not a cast.

For example:

| Code | Meaning |
|---|---|
| `x is string implies y` | `(x is string) implies y` |
| `x is string implies (y)` | `(x is string) implies (y)` |
| `if (x is string implies)` | declares the variable `implies` |
| `case string implies when implies.Length > 0:` | declares the variable `implies` |
| `(string implies, int n) = t;` | declares the variables `implies` and `n` |
| `foreach (string implies in list)` | declares the variable `implies` |
| `x is T implies or U` | declares the variable `implies` |
| `(a) implies b` | `(a) implies b` |
| `(T)implies` | casts the variable `implies` |

When `implies` is the operator, existing code is never affected: with the Roslyn compiler, the same code is a syntax error.

### Syntax tree

`A implies B` is a `BinaryExpressionSyntax` of the new kind `SyntaxKind.ImpliesExpression`. Its `OperatorToken` is a token of the new kind `SyntaxKind.ImpliesKeyword`. Where `implies` is an identifier, it is an `IdentifierToken`, as with Roslyn.

`SyntaxFacts` knows the new kinds: `GetText(SyntaxKind.ImpliesKeyword)` returns `implies`, `IsContextualKeyword` returns `true` for it, `GetContextualKeywordKinds` includes it, and `GetBinaryExpression(SyntaxKind.ImpliesKeyword)` returns `ImpliesExpression`. `SyntaxFactory.BinaryExpression(SyntaxKind.ImpliesExpression, left, right)` creates the `ImpliesKeyword` token.

As with `result`, `implies` is not added to the table of contextual keywords that `SyntaxFacts.GetContextualKeywordKind` uses: `GetContextualKeywordKind("implies")` returns `SyntaxKind.None`, and an identifier `implies` has the contextual kind `SyntaxKind.IdentifierToken`. Otherwise, Roslyn would escape a name that is exactly `implies` as `@implies` where it builds names from source names, such as a parameter called `implies` in the metadata name of an extension block, and the same library would compile differently with the C#V and Roslyn compilers. The parser recognizes the operator by the text of the identifier token.

## Semantics

In `A implies B`, `A` and `B` are each a [boolean_expression][boolean-expressions]: an expression implicitly convertible to `bool`, or of a type that defines `operator true`. Otherwise it is a compile-time error, the same as for the condition of an `if` statement: CS0029 when no conversion exists, or CS0266 when only an explicit conversion exists.

In particular, an operand of type `bool?` is an error (CS0266), as it is for `||`, although `||` reports it differently (CS0019). The `??` operator converts it, as in `(x?.IsValid ?? false) implies y`.

The result has type `bool` and is computed as follows:
1. `A` is evaluated and converted to `bool` (by implicit conversion, or by `operator true`).
2. If the result is `false`, the expression's value is `true` and `B` is not evaluated.
3. Otherwise, `B` is evaluated, converted to `bool` the same way, and that is the value.

`implies` cannot be overloaded.

There is no compound assignment operator: unlike `&=` and `|=`, `a implies= b` does not exist.

`implies` is not a pattern combinator, unlike `and`, `or` and `not`: it combines expressions, not patterns. In `x is > 0 implies y`, the pattern is `> 0`, and `x is > 0 implies < 10` is a syntax error. Inside a pattern, an implication is written with the existing combinators, as in `x is not > 0 or < 10`.

The grammar lets an operand be a `throw_expression`, but `throw` expressions are allowed only in specific places, which do not include the operands of `implies`. `a implies throw e` is a compile-time error (CS8115).

If `A` and `B` are both constant expressions, `A implies B` is a constant expression, and its value is computed with the same rules. For example, `const bool Value = true implies false;` is valid, and `Value` is `false`.

### Definite assignment

`A implies B` follows the definite assignment rules of `!A || B`. For a variable `v`:
- The state of `v` before `B` is its state after `A` when `A` is true.
- `v` is definitely assigned after `A implies B` when true if it is definitely assigned both after `A` when false, and after `B` when true.
- `v` is definitely assigned after `A implies B` when false if it is definitely assigned after `B` when false.
- `v` is definitely assigned after `A implies B` if it is definitely assigned after `A`, or after it both when true and when false.

For example, in `x is string s implies s.Length > 0`, `s` is definitely assigned in `B`, and is not definitely assigned after the whole expression.

### Nullable analysis

The nullable state follows the same rules: `B` is analyzed in the state after `A` when `A` is true. In `s is not null implies s.Length > 0`, there is no warning for the dereference of `s`.

### Expression trees

In a lambda expression converted to an expression tree, `A implies B` is represented as `OrElse(Not(A'), B')`, where `A'` and `B'` are the operands converted to `bool` as described above: a `Convert` node for a user-defined implicit conversion, a `Call` node to the method of `operator true`, and no node when the operand is already of type `bool`. These are the nodes that Roslyn produces for the condition of `?:`: for example, `t ? 1 : 2` gives `IIF(op_True(t), 1, 2)`. `Not` always applies to a `bool`, so an `operator !` of the operand type is never used. `OrElse` does not evaluate `B'` when `Not(A')` is true, so the evaluation order and short-circuiting are those of the operator.

There is no specific node for this operator, and `ExpressionType` cannot get one: it belongs to .NET, and LINQ providers would have to support it. The tree is therefore the same as the one for `!A || B`, and LINQ providers translate it without changes. For example, Entity Framework Core can translate `orders.Where(o => o.IsShipped implies o.ShipDate != null)` to a SQL predicate of the form `NOT a OR b`. The source form is lost: `ToString()` on the tree shows `(Not(o.IsShipped) OrElse (o.ShipDate != null))`.

`OrElse(Not(A'), B')` is used rather than `Condition(A', B', Constant(true))`, which matches the definition more closely, because LINQ providers translate a condition in a filter less efficiently, for example as a `CASE WHEN` expression in SQL.

### Operation tree

In the operation tree (`IOperation`), `A implies B` is an `IBinaryOperation` with the new kind `BinaryOperatorKind.Implies`. Its operands are `A'` and `B'`, converted to `bool` as described above, through implicit conversion or `operator true` operations: an implicit `IConversionOperation` for a user-defined implicit conversion, and an implicit `IUnaryOperation` of kind `UnaryOperatorKind.True` for `operator true`. These are the operations that Roslyn produces for the condition of an `if` statement. The binary operation has no operator method, and its type is `bool`.

In the control flow graph, it is lowered to branches, as `||` is: `B` is evaluated only when `A` is true. Flow analyses that work on the control flow graph therefore handle it without changes.

`A implies B` is not represented with existing operations, such as `IConditionalOperation(A', B', true)` or `ConditionalOr(Not(A'), B')`. Analyzers that suggest code fixes would recognize these patterns and rewrite the source as if it had that form. An analyzer that does not know the new kind ignores it instead.

## Scope and Effects

Unlike the `result` keyword, the operator is not limited to postconditions: it can be used in any expression, in regular code as in conditions. In the condition of a postcondition, it combines with `result`, as in `result implies version is not null`, since conditions are parsed as regular expressions.

A program that compiles with Roslyn compiles with C#V too, with the same output: `implies` is the operator only where Roslyn reports a syntax error (see [Keyword or identifier](#keyword-or-identifier)).

`implies` is not allowed in the expressions of the `#if` and `#elif` preprocessor directives. To select code, `#if A implies B` would include it whenever `A` is not defined, which is rarely what is meant. `!A || B` says the same thing more clearly. To check a configuration, its negation is also clearer, as in `#if SIGNED && !RELEASE` followed by `#error Signed builds must be release builds.` The parser of directives is not changed: `#if A implies B` is reported as with Roslyn (CS1025), and `#if implies` still tests a symbol called `implies`.

The operator introduces no new error code. The errors for invalid operands are those of existing constructs: CS0029 and CS0266 for an operand that is not a boolean expression, CS8115 for a `throw` expression, and CS1963 for a `dynamic` operand in an expression tree.

### Development tools

Visual Studio and other editors analyze the code with their own copy of Roslyn, not with the compiler used for the build. They do not know the operator, and report syntax errors on `A implies B` that the build does not report. The same is true for any C#V feature in regular code.

Hot Reload and Edit and Continue have the same limitation: during a debugging session, Visual Studio compiles the changes with its own copy of Roslyn. Since the editor sees syntax errors in a file that uses `implies` in its code, a change to that file cannot be applied, and the program must be restarted. Conditions are not affected, since documentation comments are not part of the code.

In conditions, the editor itself reports nothing, but the C#V analyzer does, since it parses conditions with the parser of the compiler that hosts it: in the editor, this is the editor's copy of Roslyn. The analyzer does not check a condition that uses `implies` when its host does not know the operator. Such a condition is checked during the build, where the C#V compiler hosts the analyzer, as described in [C-Sharp-V/Analyzer#7][analyzer-7]. `result` does not have this problem, because the analyzer handles it itself, whatever the parser.

Note: the errors shown by the editor are only visual, and do not prevent the build from succeeding. However, they can hide real errors nearby, other features of the editor, such as IntelliSense or code fixes, may not work well around the operator, and Hot Reload does not apply changes to the code that uses it. Developers who find this a problem can write `!A || B` instead, which has the same meaning and produces the same code, and keep `implies` for conditions, where the editor reports no error. An operand with a user-defined `operator true` and no implicit conversion to `bool` cannot be negated with `!`, unless its type also defines `operator !`. In that case, `A ? (B ? true : false) : true`, the definition of the operator, has the same meaning.

### Generated code

`A implies B` compiles to the same code as `!A' || B'`, where `A'` and `B'` are the operands converted to `bool`: a conditional branch on `A'`, and `B'` evaluated only when `A'` is true. When both operands are constant, the expression is replaced by its value.

### Implementation

The operator touches the following parts of the compiler:
- **Syntax**: `SyntaxKind.ImpliesKeyword = 8465`, in the free values before `ResultKeyword` (8466), and `SyntaxKind.ImpliesExpression = 9501`, after `ResultExpression` (9500). In `Syntax.xml`, `ImpliesExpression` is added to the kinds of `BinaryExpressionSyntax`, and `ImpliesKeyword` to the kinds of its `OperatorToken`, with the generated code that follows. The new `SyntaxKind` values are added to the public API of `Microsoft.CodeAnalysis.CSharp`, and `BinaryOperatorKind.Implies` to the public API of `Microsoft.CodeAnalysis`.
- **Parser**: a new precedence level between `Conditional` and `Coalescing`, recognized in `GetExpressionOperatorTokenKindAndExpressionKind` by the text `implies` of an identifier token after a complete operand. The operator is right-associative. The rules of [Keyword or identifier](#keyword-or-identifier) are applied where the parser decides whether an identifier is the name of a variable or the operand of a cast: in `IsValidPatternDesignation`, `ScanDesignation` and `ScanCast`.
- **Binding**: each operand is bound as a boolean expression, as the condition of an `if` statement is, which handles the conversions, `operator true`, `dynamic` and the errors. The result is a new bound node with two operands of type `bool`, and the type `bool`. Constant operands are folded.
- **Flow analysis**: definite assignment and nullable analysis visit the new node as described in [Semantics](#semantics), with the right operand analyzed in the state after the left operand when true.
- **Lowering**: the node is rewritten as `!A' || B'` by the local rewriter. This also gives `OrElse(Not(A'), B')` in expression trees, which are built after the local rewriter has run, from the nodes it produces.
- **Operations**: the node is exposed as an `IBinaryOperation` of kind `BinaryOperatorKind.Implies`, and lowered to branches by the control flow graph builder.

`BinaryOperatorKind.Implies` is a new public value in `Microsoft.CodeAnalysis`, the layer shared by C# and Visual Basic. Visual Basic never produces it. Its value is `0x100`, far from the existing values, so that a value added upstream after `UnsignedRightShift` (`0x19`) does not conflict with it. Code compiled against the official `Microsoft.CodeAnalysis` package cannot name it, and compares the numeric value instead, as it does for the other C#V kinds.

## Miscellaneous

If an operand of the `implies` operator has the compile-time type `dynamic`, its conversion to `bool` (steps 1 and 3) is dynamically bound. The conversion takes place at run time, using the run-time type of the operand and the same rules: an implicit conversion to `bool`, otherwise `operator true`. If neither applies, a `RuntimeBinderException` is thrown, so a `null` operand also throws. Short-circuit evaluation is unchanged: if `A` is `false`, `B` is not evaluated or converted. The compile-time type of the expression remains `bool`, because `implies` cannot be overloaded and its result cannot depend on the run-time types of its operands.

[conditional-operator]: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/expressions#1221-conditional-operator
[boolean-expressions]: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/expressions#1227-boolean-expressions
[analyzer-7]: https://github.com/C-Sharp-V/Analyzer/issues/7
