# `result` Keyword - Specification

This is the specification document for the `result` keyword, a C#V extension to the Roslyn compiler.

## Summary

This section is informative only and provides context.

In C#V, postconditions are boolean expressions that hold upon return of a method, a constructor or a property accessor, if the code can be trusted.

When a method returns, it is desirable to provide guarantees about the result, and to explain how the state of the object on which the method was executed changed. Consider for instance a factory method `Foo.CreateInstance`. Upon exit, assuming it didn't throw an exception such as `OutOfMemoryException`, the method returns a reference to an object, and never `null`.

To represent the returned value of a method in postconditions, C#V introduces the `result` contextual keyword. In the example above, `result is not null` is the postcondition that guarantees that the value returned by `Foo.CreateInstance` is never `null`.

## Detailed Design

There is a new contextual keyword, `result`, which may be used within the `condition` attribute of the `<postcondition>` documentation tag of a method, an instance constructor, including a primary constructor, a property or an indexer. On other members, such as a static constructor, an operator or a type without a primary constructor, the compiler does not check the condition, and the C#V analyzer reports the tag as not supported ([CSV2000][csv2000]).

The keyword behaves like `field` in a property accessor, introduced in C# 14: it is a keyword token in the syntax tree, as described in [Syntax](#syntax), and `@result` is an ordinary identifier. It is not like `value` in a property setter, which is an identifier bound to an implicit parameter, and that `@value` does not escape.

Unlike `field`, the keyword does not depend on the language version: it is available whatever the value of `LangVersion`.

Example:

```cs
/// <summary>
/// Creates a new instance of the <see cref="Foo"/> class.
/// </summary>
/// <returns>The new instance.</returns>
/// <postcondition condition="result is not null">The result is never <see langword="null"/>.</postcondition>
public static Foo CreateInstance()
    => new Foo();
```

Outside this specific context, `result` is not treated as a keyword but as any other identifier like it would be without the C#V extension. In particular, in a precondition, `result` is an ordinary identifier.

The keyword is case-sensitive: `Result` with an upper case `R` is different from `result`.

`result` is a keyword only when it's written as a simple name where an expression is expected, as in `result.Length`, `result()` or `result[0]`, and is not followed by `::`. It is an identifier when it is:
+ the name of a member access: `this.result`, `Foo.result` or `x?.result`;
+ the right part of a qualified name: `typeof(Foo.result)` or `global::result`;
+ the left part of an alias-qualified name: `result::Foo`;
+ in a position where a type is expected: `typeof(result)`, `default(result)`, `(result)x` or `x is result`;
+ the name of a named argument or of a property pattern, including the first name of an extended property pattern: `IsValid(result: 0)`, `x is { result: 0 }` or `x is { result.Length: 0 }`;
+ the name of a member of an anonymous type: `new { result = 0 }`;
+ the name of a declaration: see [Name Collision](#name-collision).

## Name Collision

A method, a constructor or an indexer can declare a parameter called `result`, and a class can declare a member with that name as well, such as a property or a field. In a postcondition, these identifiers can be reached by escaping the keyword: `@result`.

Example:

```cs
/// <summary>
/// Parses a string to create a new instance of the <see cref="Foo"/> class.
/// </summary>
/// <param name="s">The string to parse.</param>
/// <param name="result">The created instance upon return if successful; otherwise, <see langword="null"/>.</param>
/// <returns><see langword="true"/> if successful; otherwise, <see langword="false"/>.</returns>
/// <postcondition condition="result is false || @result is not null">If successful, <paramref name="result"/> is not <see langword="null"/>.</postcondition>
public static bool TryParse(string s, out Foo? result)
{
    result = null;
    ...
    return result is not null;
}
```

The keyword also takes precedence over a variable called `result` declared in the condition, such as a parameter of a lambda expression, a pattern variable or a range variable of a query expression. Such a variable must be declared and referenced as `@result`, as in `items.All(@result => result >= @result)`. A declaration of `result` without `@`, as in `x is int result`, makes the condition invalid, as a variable called `field` in a property accessor is an error (CS9272). The compiler does not report it, since it reports no other error in conditions than those described in [Scope and Effects](#scope-and-effects): the C#V analyzer reports it as an invalid condition.

There is still a possible confusion between the keyword and a local variable called `result`, even though the local variable is invisible to the postcondition. To mitigate this, the C#V analyzer issues a warning if the method declares a local variable `result` and has a `return` statement whose expression is not that local, possibly in parentheses or followed by `!`. Lambdas and local functions are not analyzed. The warning is not issued if `result` is a parameter, a member or anything other than a local variable. It is issued as a convenience, to warn developers about a possible misuse of the variable.

## Syntax

This section describes the syntax trees that the C#V compiler produces for conditions, which analyzers and other tools can see.

The documentation comment is parsed as with Roslyn: the `condition` attribute of a `<postcondition>` tag is an `XmlTextAttributeSyntax` that contains the text of the condition. A new kind of attribute node would change what every tool sees in documentation comments, and break the tools that are built against the official Roslyn and read the condition as text, such as the C#V analyzer.

The condition is parsed in its own syntax tree. The text parsed is the value of the attribute with its XML entities decoded: `a &amp;&amp; result` is parsed as `a && result`. A diagnostic in the condition is reported at the position of the corresponding text in the source, after any entity.

In this tree, the keyword is a token of kind `SyntaxKind.ResultKeyword`, in a `ResultExpressionSyntax` node, as `field` is a `SyntaxKind.FieldKeyword` token in a `FieldExpressionSyntax` node. A tool that has the tree recognizes the keyword, and tells it from `@result`, without binding the condition. `@result`, and `result` in the positions listed in [Detailed Design](#detailed-design) where it is an identifier, are `IdentifierToken` tokens.

A tool compiled against the official Roslyn packages can get this tree with `SyntaxFactory.ParseExpression` and the `csharpv-postcondition` parse feature, as described in [Conditions in tools][old-spec-tools] in the `old` operator specification. A `ResultExpressionSyntax` node that such a tool inserts in a method body, to bind the condition, is reported with [CS0103][error-cs0103]: the tool replaces it with the returned value, as the C#V analyzer does.

Unlike `field`, `result` is not a contextual keyword outside conditions: `SyntaxFacts.GetContextualKeywordKind("result")` returns `SyntaxKind.None`, as with Roslyn, and an identifier `result` in regular code has the contextual kind `SyntaxKind.IdentifierToken`. `field` has been in this table since C# 1, as an attribute target (`[field: ...]`). Adding `result` would change what tools see for every identifier `result`, and the metadata name of an extension block that uses a type called `result`, since Roslyn escapes the names of contextual keywords when it builds these names.

## Semantics

The type and validity of `result` depend on the member that the postcondition documents: a method, as described in [Methods](#methods), a constructor, as described in [Constructors](#constructors), or the accessors of a property or an indexer, as described in [Properties and indexers](#properties-and-indexers). The value of the parameters in a postcondition is described in [Parameters](#parameters).

### Methods

The type and validity of `result` depend on the return type of the method, and not on whether the method is `async`: the `async` modifier is an implementation detail, invisible to the clients of the method. For the rules below, an `async` method is treated as if it were not `async`: its return type is the declared one.

#### Task types

If the method returns `Task<T>` or `ValueTask<T>`, the `result` keyword represents the returned value after completion of the task, and its type is `T`.

If the method returns `Task` or `ValueTask`, using the `result` keyword in the condition is an error. The diagnostic reported is [CS0103][error-cs0103]: the name 'result' does not exist in the current context.

Other task types, such as a custom type declared with `AsyncMethodBuilderAttribute`, follow the rules of the other return types below.

#### Other return types

If the method is *return-no-value* in [§15.6 of the C# specification][methods-spec], using the `result` keyword in the condition is an error. The diagnostic reported is [CS0103][error-cs0103]: the name 'result' does not exist in the current context.

If the method is *return-by-ref*, the `result` keyword is an alias to the referenced variable. In any case, `result` cannot be assigned, since a condition has no side effects.

If the method is *return-by-value*, `result` represents the returned value and its type is the same as the method's return type.

#### Iterators

An iterator, a method that contains `yield return` or `yield break`, follows the rules of its return type, as any other method: `result` represents the returned enumerable or enumerator. As with the `async` modifier, the use of `yield` is an implementation detail, invisible to the clients of the method: an iterator cannot be told apart from a method that returns the same sequence, for example with `return Items.Where(...)`.

The postconditions of an iterator describe the state when the call returns. At that point, the body of the iterator has not run yet: it runs during the enumeration, which can happen later, partially, several times or never. A postcondition therefore cannot describe the elements of the sequence or the effects of the enumeration. The same rules apply to a `get` accessor that is an iterator, and to an `async` iterator that returns `IAsyncEnumerable<T>` or `IAsyncEnumerator<T>`, which is not a task type.

### Constructors

An instance constructor has no return value, as a method that returns `void`: using the `result` keyword in the condition is an error, even if a parameter of the constructor or a member of the type is called `result`. The diagnostic reported is [CS0103][error-cs0103]. A postcondition of a constructor describes the created object, through its members.

A primary constructor is documented by the comment of its type. The postconditions in the comment of a type that has a primary constructor are checked as those of that constructor. The postconditions of a type without a primary constructor, and those of a static constructor, are not checked: the C#V analyzer reports their tags ([CSV2000][csv2000]).

Example:

```cs
/// <summary>
/// Initializes a new instance of the <see cref="Counter"/> class.
/// </summary>
/// <param name="start">The initial count.</param>
/// <postcondition condition="Count == start">The count is the initial count.</postcondition>
/// <postcondition condition="result is not null">The result is not null.</postcondition> // CS0103: the constructor has no return value
public Counter(int start)
{
    Count = start;
}
```

### Properties and indexers

Accessors cannot have their own documentation comment (CS1587): the postconditions of the accessors of a property or an indexer are in the comment of the property or the indexer. The optional `accessor` attribute of the `<postcondition>` tag selects the accessor a postcondition applies to: `get` for the `get` accessor, and `set` for the `set` or `init` accessor. The value is compared case-sensitively.

A `get` accessor follows the rules of a method whose return type is the type of the property or the indexer, as described in [Methods](#methods): `result` represents the returned value, or is an alias to the referenced variable if the property returns by reference. If the type of the property is `Task<T>` or `ValueTask<T>`, `result` represents the value after completion of the task, and if it is `Task` or `ValueTask`, the `get` accessor has no return value. A `set` or `init` accessor has no return value, as a method that returns `void`.

The postcondition is checked as follows:
+ With `accessor="get"`, against the `get` accessor: if it has a return value, `result` is valid, and is an error only in the argument of `nameof`, as described in [Miscellaneous](#miscellaneous). Otherwise, using `result` is an error, and the diagnostic reported is [CS0103][error-cs0103].
+ With `accessor="set"`, against the `set` or `init` accessor: using `result` is an error, and the diagnostic reported is [CS0103][error-cs0103].
+ Without the `accessor` attribute, against every accessor of the property or the indexer: using `result` is an error if it has a `set` or `init` accessor, even if it also has a `get` accessor, and the diagnostic reported is [CS0103][error-cs0103]. Otherwise, the postcondition is checked as with `accessor="get"`.
+ With another value of the `accessor` attribute, such as `Get` or `add`, or with a value that names an accessor the property or the indexer does not have, the postcondition is not checked. The `accessor` attribute is a C#V extension: the compiler reads it only to choose the accessors, and does not report an invalid value, which the C#V analyzer reports ([CSV2011][csv2011]).

On a method or a constructor, the `accessor` attribute is ignored, and the postcondition is checked as if it did not have the attribute. The C#V analyzer reports the attribute as well ([CSV2011][csv2011]).

A `result` keyword is reported once, even if it is invalid for several accessors.

Example:

```cs
/// <summary>
/// Gets or sets the number of items.
/// </summary>
/// <postcondition accessor="get" condition="result >= 0">The number of items is not negative.</postcondition>
/// <postcondition condition="result >= 0">The number of items is not negative.</postcondition> // CS0103: the property has a set accessor
public int Count { get; set => field = Math.Max(value, 0); }
```

### Parameters

This section applies to every postcondition, whether it uses `result` or not. It is informative for the compiler, which binds a parameter in a condition the same way in all cases: it defines the meaning of the postcondition, for developers and for verification tools.

The value of a parameter in a postcondition depends on how the parameter is passed:
+ A parameter passed by value, including the implicit `value` parameter of a `set` or `init` accessor, designates its value on entry, even if the member assigns it. The parameter is a copy that the caller cannot see after the call, and a postcondition is a guarantee given to the caller: it refers to the value that the caller passed. In the example of [Constructors](#constructors), `Count == start` means that `Count` is the value passed as `start`, even if the constructor modifies `start` afterwards.
+ A parameter passed by reference, with `in`, `ref readonly`, `ref` or `out`, designates the variable of the caller, and its value on exit. The variable can change during the call, even for an `in` or `ref readonly` parameter, which the member cannot assign but can modify another way, for example through a field passed as the argument, as in `M(in Field)`.

## Scope and Effects

The extension affects only the expression in the `condition` attribute of `<postcondition>` documentation tags. Everywhere else, including in preconditions and in the rest of the documentation comments, the compiler behaves as Roslyn does.

A postcondition is checked where it is written, against the member it documents. A documentation comment with badly formed XML, which Roslyn reports with CS1570, such as a tag with several `condition` attributes or a condition with `&&` instead of `&amp;&amp;`, is not checked: Roslyn does not process such a comment, and does not check anything else in it either. A malformed `<postcondition>` tag, such as one with an attribute other than `condition`, is checked as well. For a partial method, constructor or property, each postcondition is checked on the part where it is written, the definition or the implementation, even if Roslyn leaves the comment of that part out of the documentation file. A postcondition that a member could inherit through `<inheritdoc/>` is not checked against that member.

The extension has no effect on the generated code: conditions produce no instruction and no runtime check, and the compiled program is the same as with Roslyn. The documentation file is not changed either: the `condition` attribute is copied as written, including `result` and `@result`.

The only effect of the extension is to report errors in postconditions: the error described in [Semantics](#semantics) (CS0103) when `result` is used where it is not valid, and the errors described in [Miscellaneous](#miscellaneous) (CS8081 and CS8082) for `result` in the argument of `nameof` where `result` is valid. A program that compiles with Roslyn either compiles with C#V too, with the same output, or fails with one of these errors.

The compiler reports no other error in conditions. A condition with a syntax error is not checked at all: the compiler reports nothing for it, not even CS0103, CS8081 or CS8082 for a `result` it contains. The C#V analyzer parses conditions again and reports any invalid condition, such as one with a syntax error, a type mismatch or an unknown name, with a more general diagnostic ([CSV2006][csv2006] for a postcondition). It also reports that diagnostic for a condition where the compiler reports CS0103, CS8081 or CS8082, except in a malformed `<postcondition>` tag, such as one with an attribute other than `condition`, which the analyzer reports with [CSV2005][csv2005] instead. More detailed diagnostics will be provided by another tool in the future.

These diagnostics are errors, and not warnings like other problems in documentation comments, such as an unresolved `cref` (CS1574). A developer who selects the C#V compiler expects it to know about postconditions, and the build fails on a postcondition that misuses `result`.

Conditions are checked only when the documentation mode is `Diagnose`. This is the case when the compiler is called with the `/doc` option, which MSBuild passes when `GenerateDocumentationFile` is `true`. Otherwise, documentation comments are not parsed, and the compiler does not check conditions.

## Miscellaneous

`result` in the argument of `nameof` is always an error, as `field` is in a property accessor, even if a parameter of the member or a member of the type is called `result`:
+ In a postcondition where `result` is valid, the diagnostic reported for `nameof(result)` is CS8081: expression does not have a name. The returned value is not a named entity, like the backing field of a property. For `result` as the left part of a member access, as in `nameof(result.Length)`, the diagnostic reported is CS8082: sub-expression cannot be used in an argument to nameof.
+ In a postcondition where `result` is not valid, it is an error like any other use of the keyword, and the diagnostic reported is [CS0103][error-cs0103].

As with the standard rules, this applies only when `nameof` is the operator, and not a method called `nameof` that is in scope where the documented member is declared. The condition uses `nameof(@result)` to get the name of a parameter or a member called `result`, which follows the standard rules for `nameof`.

[methods-spec]: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/classes#156-methods
[error-cs0103]: https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/cs0103
[csv2000]: https://github.com/C-Sharp-V/Analyzer/blob/master/Doc/Analyzer-Specification.md#csv2000-contract-tag-not-supported-on-this-member
[csv2005]: https://github.com/C-Sharp-V/Analyzer/blob/master/Doc/Analyzer-Specification.md#csv2005-malformed-postcondition
[csv2006]: https://github.com/C-Sharp-V/Analyzer/blob/master/Doc/Analyzer-Specification.md#csv2006-invalid-condition-in-postcondition
[csv2011]: https://github.com/C-Sharp-V/Analyzer/blob/master/Doc/Analyzer-Specification.md#csv2011-invalid-accessor
[old-spec-tools]: OldOperator-Specification.md#conditions-in-tools
