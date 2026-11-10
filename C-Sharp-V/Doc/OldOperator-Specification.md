# `old` Operator - Specification

This is the specification document for the `old` operator, a C#V extension to the Roslyn compiler.

## Summary

This section is informative only and provides context.

In C#V, preconditions and postconditions describe code contracts for methods, using boolean expressions. In postconditions, it is sometimes convenient to compare the value of a property or a field before and after the execution of the method. Creating a local variable that holds the previous value when entering the method is not practical, because postconditions don't have access to local variables.

Instead, the `old` operator gives this value.

For example, a postcondition for `Collection.Add` could be `Count == old Count + 1`, which means that after `Add` exits, the count of items has been incremented.

Since C#V is an extension of the C# Roslyn compiler dedicated to code verification, it is natural, and inexpensive, to provide this operator.

## Detailed Design

There is a new contextual keyword, `old`, and a new unary operator, `old e`, which may be used within the `condition` attribute of the `<postcondition>` documentation tag of the members that support postconditions: a method, an instance constructor, including a primary constructor, a property or an indexer, as described in the [`result` keyword specification][result-spec]. In this specification, the method designates the member that the postcondition documents.

The value of `old e` is the value that the operand `e` has in the state of the program on entry to the method, as defined in [Semantics](#semantics). Its type is the type of `e`.

The operand is part of the condition, and follows the same rules as the rest of the condition: it has no side effects. As with `result`, these rules are checked by the C#V analyzer, not by the compiler.

The extension has no effect on the generated code: as for other conditions, `old e` produces no instruction and no runtime check. The value of `old e` gives the meaning of the postcondition, for developers and for verification tools.

The `old` keyword does not depend on the language version: it is available whatever the value of `LangVersion`.

Example:

```cs
internal class Collection<T>
{
    private readonly List<T> Items = [];

    /// <summary>
    /// Gets the count of elements.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Adds an element.
    /// </summary>
    /// <param name="item">The element to add.</param>
    /// <postcondition condition="Count == old Count + 1">
    /// The count of elements is incremented.
    /// </postcondition>
    public void Add(T item)
    {
        Items.Add(item);
        Count++;
    }
}
```

Outside this specific context, `old` is not treated as a keyword but as any other identifier, as it would be without the C#V extension. In particular, in a precondition, in an invariant and in regular code, `old` is an ordinary identifier, and code that is valid with the Roslyn compiler keeps its meaning with the C#V compiler.

The keyword is case-sensitive: `Old` with an upper case `O` is different from `old`.

## Syntax

### Keyword or identifier

In a postcondition, `old` is the keyword when it is written as a simple name where an expression is expected, as `result` is. It is then the operator, and must be followed by its operand. `@old` is always an identifier.

As for `result`, `old` is an identifier when it is:
+ the name of a member access: `this.old`, `Foo.old` or `x?.old`;
+ the right part of a qualified name: `typeof(Foo.old)` or `global::old`;
+ the left part of an alias-qualified name: `old::Foo`;
+ in a position where a type is expected: `typeof(old)`, `default(old)` or `x is old`;
+ the name of a named argument or of a property pattern, including the first name of an extended property pattern: `IsValid(old: 0)`, `x is { old: 0 }` or `x is { old.Length: 0 }`;
+ the name of a member of an anonymous type: `new { old = 0 }`.

Everywhere else, `old` is the keyword, even where `old` followed by the next token would also be valid C#, such as `old(x)`, `old[0]`, `old.Count`, `old + 1` or `old - x`. A method, a field, a property, a parameter or any other symbol called `old` is reached in a postcondition by escaping the keyword: `@old(x)`, `@old[0]`, `@old.Count`, `@old + 1` or `@old - x`. In `old - x`, `-x` is not the operand of the operator, since a unary minus is not a primary expression: `old - x` is a syntax error, and not a subtraction.

The keyword also takes precedence over a variable called `old` declared in the condition, such as a parameter of a lambda expression, a pattern variable or a range variable of a query expression. Such a variable must be declared and referenced as `@old`. A declaration of `old` without `@`, as in `x is int old`, makes the condition invalid, as a declaration of `result` does.

### Grammar

The grammar of unary expressions ([§12.9][unary-operators]) changes as follows in postconditions:

```ANTLR
unary_expression
    : primary_expression
    | old_expression
    | '+' unary_expression
    | '-' unary_expression
    | logical_negation_operator unary_expression
    | '~' unary_expression
    | '^' unary_expression
    | pre_increment_expression
    | pre_decrement_expression
    | cast_expression
    | await_expression
    | pointer_indirection_expression
    | addressof_expression
    ;

old_expression
    : 'old' primary_expression
    ;
```

The operand of `old` is a primary expression: member accesses, element accesses, invocations, `?.` and the null-forgiving `!` bind tighter than `old`, and all other operators bind looser. For example:
+ `old Items.Count` means `old (Items.Count)`: the number of items on entry.
+ `(old Items).Count` is the current number of items in the list that `Items` referenced on entry. If the method adds an item to that list without replacing it, `(old Items).Count` is the same as `Items.Count`.
+ `old x?.Value` means `old (x?.Value)`, and `old x!` means `old (x!)`.
+ `old Count + 1` means `(old Count) + 1`, and `old x is null` means `(old x) is null`.
+ `-old x` means `-(old x)`, and `!old IsEmpty` means `!(old IsEmpty)`.
+ `old -x`, `old !IsEmpty` and `old (int)x` are syntax errors: the operand is written in parentheses, as in `old (-x)` or `old ((int)x)`.
+ `old old x` is a syntax error, since `old x` is not a primary expression.

`old e` combines with the other C#V extensions as any unary expression does: `result implies Count == old Count + 1` means `result implies (Count == ((old Count) + 1))`.

### Syntax tree

The condition of a postcondition is parsed in its own syntax tree, as described in the [`result` keyword specification][result-spec-syntax]: the documentation comment itself is parsed as with Roslyn.

In this tree, `old e` is a `PrefixUnaryExpressionSyntax` of the new kind `SyntaxKind.OldExpression`. Its `OperatorToken` is a token of the new kind `SyntaxKind.OldKeyword`, and its `Operand` is `e`. A tool that has the tree recognizes the operator, and tells it from `@old`, without binding the condition. `@old`, and `old` in the positions listed in [Keyword or identifier](#keyword-or-identifier) where it is an identifier, are `IdentifierToken` tokens.

`old e` is represented with the existing node of unary operators, as `A implies B` is represented with the existing node of binary operators, rather than with a new node: a tool that walks the operands of unary expressions visits the operand of `old` without changes.

`SyntaxFacts` knows the new kinds: `GetText(SyntaxKind.OldKeyword)` returns `old`, `IsContextualKeyword` returns `true` for it, `GetContextualKeywordKinds` includes it, and `GetPrefixUnaryExpression(SyntaxKind.OldKeyword)` returns `OldExpression`. `SyntaxFactory.PrefixUnaryExpression(SyntaxKind.OldExpression, operand)` creates the `OldKeyword` token.

As with `result` and `implies`, `old` is not added to the table of contextual keywords that `SyntaxFacts.GetContextualKeywordKind` uses: `GetContextualKeywordKind("old")` returns `SyntaxKind.None`, and an identifier `old` in regular code has the contextual kind `SyntaxKind.IdentifierToken`. Otherwise, Roslyn would escape a name that is exactly `old` as `@old` where it builds names from source names, and the same library would compile differently with the C#V and Roslyn compilers.

## Semantics

### State on entry

The state on entry depends on the member:
+ For a method, a property accessor or an indexer accessor, it is the state of the program when the member is called, before the first statement of its body is executed.
+ For an instance constructor, it is the state after the constructor initializer, `base(...)` or `this(...)`, has run, before the first statement of the constructor body is executed. Fields and properties have their initialized value, whatever it is: the value of their initializer, the value assigned by the constructor called through `this(...)` or `base(...)`, or otherwise their default value. A primary constructor has no body: its state on entry is the state at the end of the initialization.

For an `async` method, the state on entry is the state when the method is called, and not when it resumes after an `await`. The postcondition describes the state when the returned task completes. Other code may change the program state between the call and the completion, for example while the method awaits: `old e` is the value of `e` at the call, and does not reflect these changes. The same applies to an `async` property or indexer.

For an iterator, the state on entry is also the state when the method is called. Its postconditions describe the state when the call returns, before its body runs, as described in [Iterators][result-spec-iterators] in the `result` keyword specification. `old e` is valid, but has the same value as `e`, and the C#V analyzer warns about it, as described in [Operand](#operand).

### Operand

`old` may be applied to any expression whose value exists on entry, including a constant: `old 5` is valid, and its value is `5`.

The value of `old e` is always a value, even if `e` is a reference to a variable, such as a `ref` local or the call of a method that returns by reference, as in `old GetRef()`: it is the value of the referenced variable on entry, and not a reference that would give its current value. `old e` is not a variable: it cannot be assigned or passed by reference, and `old s.Field`, where `s` is a struct, is a copy of the field.

The operand must have a type: its type is the type of `old e`. An operand without a natural type, such as `null`, `default`, a collection expression, a target-typed `new()`, a lambda expression or a method group, makes the condition invalid. A lambda expression or a method group is invalid even if it has a natural delegate type, as in `old ((int x) => x)`: the old value of a delegate created for the condition is meaningless. `old e` is not target-typed: the type of the operand does not depend on the context, as it would in parentheses.

The C#V analyzer warns about `old e` when its value is always the same as the value of `e`, since `old` has no effect:
+ `e` is a constant expression;
+ `e` is a parameter passed by value, as described in [Parameters](#parameters);
+ `e` is `this` in a class, since the reference cannot change;
+ the method is an iterator, as described in [State on entry](#state-on-entry).

The operand must not use:
+ `result`, since the returned value does not exist on entry, as in `old result` or `old result.Length`;
+ a variable declared in the condition outside the operand, such as a parameter of a lambda expression, a pattern variable or a range variable of a query expression: `items.All(i => i > old Minimum)` is valid, but `items.All(i => old i.Value > 0)` is not. A variable declared in the operand itself is evaluated on entry with the rest of the operand: `old Items.Count(i => i > 0)` and `old (x is int n ? n : 0)` are valid;
+ an `out` parameter, which is not assigned on entry, as described in [Parameters](#parameters);
+ another `old` operator, as in `old (old x)`.

`old` is valid on `this` in a struct, where it gives a copy of the struct on entry.

`old e` has no name: in a postcondition, `nameof(old e)` is an error, as `nameof(result)` is (CS8081). As with `result`, this applies only when `nameof` is the operator, and not a method called `nameof`.

### Parameters

The value of a parameter in a postcondition, and of `old` applied to it, depends on how the parameter is passed:

| Parameter | `p` in a postcondition | `old p` |
|---|---|---|
| By value | The value on entry. | The value on entry, the same as `p`. |
| `in`, `ref readonly` or `ref` | The value of the referenced variable on exit. | The value of the referenced variable on entry. |
| `out` | The value on exit. | Invalid, since the parameter is not assigned on entry. |

The value of `p` is the one defined in [Parameters][result-spec-parameters] of the `result` keyword specification, which explains these rules. `old` is useful only on a parameter passed with `in`, `ref readonly` or `ref`, since the referenced variable can change during the call. On a parameter passed by value, it is valid, and the C#V analyzer warns about it, as described in [Operand](#operand).

### Well-definedness

The operand must be well defined in the state on entry wherever the postcondition evaluates it: its evaluation in that state must not throw an exception, for example by dereferencing `null`, accessing an element out of range or dividing by zero. Otherwise, the postcondition is invalid. Since no code is generated, this is not checked at run time: a verification tool proves it, usually from the preconditions of the method.

The operand is evaluated only where the postcondition evaluates it, following the short-circuit rules of `&&`, `||`, `?:`, `??`, `?.` and `implies`. For example, in `old Items is not null implies Count == old Items.Count`, `old Items.Count` needs to be well defined only when `old Items` is not `null`.

### Properties and indexers

`old` may be used in the postconditions of all accessors, including those that apply to a `get` accessor (`accessor="get"`). A `get` accessor is not expected to change the state of the program, but it can, for example to cache a value.

## Scope and Effects

The extension affects only the expression in the `condition` attribute of `<postcondition>` documentation tags. Everywhere else, including in preconditions, in invariants and in the rest of the documentation comments, the compiler behaves as Roslyn does. Postconditions are checked under the same conditions as for `result`: where they are written, against the member they document, in well-formed documentation comments, and only when the documentation mode is `Diagnose`, as when `GenerateDocumentationFile` is `true`.

The extension has no effect on the generated code, and the documentation file is not changed: the `condition` attribute is copied as written, including `old` and `@old`.

### Diagnostics

As for `result`, the compiler reports few errors in conditions, and the C#V analyzer reports the others. A condition with a syntax error, such as `old -x`, `old old x` or `old` without an operand, is not checked by the compiler: it reports nothing for it.

The compiler reports the following errors in a condition without syntax errors:
+ `result` in the operand of `old`, as in `old result.Length`, is reported with [CS0103][error-cs0103]: the name 'result' does not exist in the current context, since the returned value does not exist on entry. The error is reported even if `result` is valid elsewhere in the condition, and it is reported once if `result` is not valid in the condition at all.
+ `nameof(old e)` is reported with CS8081: expression does not have a name. As with `result`, this applies only when `nameof` is the operator, and not a method called `nameof` that is in scope where the documented member is declared.

These errors are added to those of the `result` keyword. A program that compiles with Roslyn either compiles with C#V too, with the same output, or fails with one of these errors.

The C#V analyzer reports any other invalid use of `old` as an invalid condition ([CSV2006][csv2006]), along with the other rules of conditions:
+ a syntax error;
+ an operand that uses another `old` operator, an `out` parameter, or a variable declared in the condition outside the operand;
+ an operand without a natural type;
+ a declaration of a variable called `old` without `@`.

As for `result`, the analyzer also reports CSV2006 for a condition where the compiler reports CS0103 or CS8081 for `old`.

It also reports the warning of [Operand](#operand), when `old e` always has the same value as `e` ([C-Sharp-V/Analyzer#18][analyzer-18]).

### Conditions in tools

The compiler parses the condition of a postcondition with an internal entry point. A tool compiled against the official Roslyn packages, such as the C#V analyzer, cannot call it: it parses a condition with the public `SyntaxFactory.ParseExpression`, which parses regular code, where `result` and `old` are identifiers.

To parse a condition as the compiler does, a tool passes parse options with the feature `csharpv-postcondition`, whatever its value, as in `options.WithFeatures([new("csharpv-postcondition", "true")])`. `SyntaxFactory.ParseExpression` then parses the text as the condition of a postcondition: `result` and `old` are keywords, as described in [Keyword or identifier](#keyword-or-identifier), and the tree is the one described in [Syntax tree](#syntax-tree). Features are a standard mechanism of Roslyn, and Roslyn ignores a feature it does not know: with Roslyn, the option has no effect, and a tool can use it whatever the compiler that hosts it.

The feature affects only `SyntaxFactory.ParseExpression`. Syntax trees, such as those created with `CSharpSyntaxTree.ParseText` or by a project that sets the feature with the `Features` MSBuild property, are parsed as without it. Otherwise, `result` would be a keyword in all the code of the tree, and any local variable called `result` would be an error.

To bind a condition, a tool inserts the parsed expression in a method body, in a copy of the syntax tree of the documented member, as the C#V analyzer does. It inserts the expression as a node, since the text of the method body would be parsed as regular code. The tool replaces the `result` keyword, as the C#V analyzer replaces it with a local variable: the binder reports `result` in a method body with [CS0103][error-cs0103].

In a method body, the binder binds `old e` as `e`, whose type and value it has, and reports an error if the operand has no natural type. Flow analysis visits the operand as any operand. The restrictions of [Operand](#operand) are not checked by the binder, but by the tool, which knows that the method body stands for a postcondition.

Code that contains `old e` cannot be emitted: the parser never creates the node in a syntax tree, but a tool can insert it, and emitting such a compilation reports CS7900, on the keyword: Keyword 'old' is not allowed outside the condition of a postcondition. The error is reported when the method body is lowered, which happens only during emit, so a compilation that is only bound, as the copy of the C#V analyzer, is not affected.

### Operation tree

The compiler does not bind the conditions of the documented member, so `old e` is not represented in its operation tree. In a method body where a tool inserts it, as described in [Conditions in tools](#conditions-in-tools), `old e` is an `IUnaryOperation` with the new kind `UnaryOperatorKind.Old`. Its operand is the operation of `e`, and its type is the type of `e`. The operation has no operator method, and is neither lifted nor checked.

In the control flow graph, it is a unary operation whose operand is evaluated as any operand.

`UnaryOperatorKind.Old` is a new public value in `Microsoft.CodeAnalysis`, the layer shared by C# and Visual Basic. Visual Basic never produces it. Its value is `0x100`, far from the existing values, so that a value added upstream after `Hat` (`0x7`) does not conflict with it, as `BinaryOperatorKind.Implies` is. Code compiled against the official `Microsoft.CodeAnalysis` package cannot name it, and compares the numeric value instead.

### Development tools

Since `old` is a keyword only in conditions, which are in documentation comments, editors such as Visual Studio report no syntax error on it, and Hot Reload and Edit and Continue are not affected.

In the editor, the C#V analyzer runs on the editor's own copy of Roslyn, which ignores the `csharpv-postcondition` feature: `old` is an identifier, and a condition that uses it has a syntax error. As for `implies` ([C-Sharp-V/Analyzer#7][analyzer-7]), the analyzer does not check such a condition when its host does not know the operator. It is checked during the build, where the C#V compiler hosts the analyzer. `result` is not affected, since the analyzer handles it itself whatever the parser.

### Implementation

The operator touches the following parts of the compiler:
- **Syntax**: `SyntaxKind.OldKeyword = 8464`, in the free values just below `ImpliesKeyword` (8465), and `SyntaxKind.OldExpression = 9502`, after `ImpliesExpression` (9501). In `Syntax.xml`, `OldExpression` is added to the kinds of `PrefixUnaryExpressionSyntax`, and `OldKeyword` to the kinds of its `OperatorToken`, with the generated code that follows. The new `SyntaxKind` values are added to the public API of `Microsoft.CodeAnalysis.CSharp`, and `SyntaxFacts` is updated as described in [Syntax tree](#syntax-tree).
- **Parser**: when the parser parses the condition of a postcondition, as it does for `result`, an identifier token with the text `old` at the start of an operand, in a position where a unary operator can appear, is the operator, unless it is followed by `::`. The operand is parsed as a primary expression, with its postfix operators. An operand that is not a primary expression, such as a unary expression or a cast, is a syntax error. `OldExpression` has the precedence of unary operators. `SyntaxFactory.ParseExpression` parses the text as a condition when its parse options have the `csharpv-postcondition` feature.
- **Checks**: the walker of documentation comments that checks `result` in postconditions also reports the errors of [Diagnostics](#diagnostics).
- **Binding**: `old e` is bound to a new bound node with the operand `e`, bound to its natural type, and its type. The node is a value, not a variable. An operand without a natural type is reported with CS8310 (operator cannot be applied to operand), as for the other unary operators, except a collection expression, which is reported with CS9176 (no target type for the collection expression). `result` in a method body is reported with CS0103.
- **Flow analysis**: definite assignment and nullable analysis visit the operand of the new node.
- **Lowering**: the new node is reported as an error, as described in [Conditions in tools](#conditions-in-tools). The error is a new `ErrorCode` member, `ERR_OldKeywordNotAllowed = 7900`, classified as a build-only diagnostic, since it is reported only during emit.
- **Error codes**: CS7900 to CS7999 are reserved for the diagnostics of C#V. They are at the end of the range CS7104 to CS8000, which Roslyn left unused when it moved on to CS8001, and does not extend: new diagnostics of Roslyn are numbered after the last code. A retired code of Roslyn is not reused, since its documentation and older compilers still give it its former meaning.
- **Operations**: the node is exposed as an `IUnaryOperation` of kind `UnaryOperatorKind.Old`.

## Future Work

`old` could be allowed in invariants, to relate successive states of an object, as the history constraints of JML do: for example, to state that `Count` never decreases.

[result-spec]: ResultKeyword-Specification.md
[result-spec-parameters]: ResultKeyword-Specification.md#parameters
[result-spec-iterators]: ResultKeyword-Specification.md#iterators
[result-spec-syntax]: ResultKeyword-Specification.md#syntax
[error-cs0103]: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/cs0103
[csv2006]: https://github.com/C-Sharp-V/Analyzer/blob/master/Doc/Analyzer-Specification.md#csv2006-invalid-condition-in-postcondition
[analyzer-18]: https://github.com/C-Sharp-V/Analyzer/issues/18
[analyzer-7]: https://github.com/C-Sharp-V/Analyzer/issues/7
[unary-operators]: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/expressions#129-unary-operators
