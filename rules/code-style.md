# Code style

> **Required:** every member documented, every block braced, every change tested.
> [documentation.md](documentation.md) · [testing.md](testing.md)

## Braces on every block: build error

Every `if`, `else`, `else if`, `for`, `foreach`, `while`, `do`, `using`, `lock`, `fixed`, `try`,
`catch` and `finally` body is a `{ }` block. No single-statement bodies, no same-line bodies.

```csharp
// Correct
if (order is null)
{
    return Pending();
}

// Wrong: a build error, not a style nit
if (order is null) return Pending();
```

Expression-bodied members (`=> expr`) are allowed for a member whose whole body is one
expression with no branching. A method containing a condition uses a block body. Ternaries and
`switch` expressions are expressions, not control flow, and stay.

Enforced by `.editorconfig` (`csharp_prefer_braces = true:error`, `IDE0011` as an error) with
`EnforceCodeStyleInBuild` on, so `dotnet build` fails.

## C#

- **.NET 8 target, C# 12.** The SDK package targets `net8.0`, so the plugin does too and loads in
  any later host. File-scoped namespaces. `sealed` on every class not designed for inheritance.
- **Explicit constructors for anything that holds a collaborator.** Each dependency is a
  `private readonly` field with its own `<summary>` saying what it is for in this class,
  assigned in a constructor documented with one `<param>` per parameter. Primary constructors
  stay right for records and for types whose constructor only forwards to a base.
- **Records** for value types and DTOs: `sealed record`, positional, documented per parameter.
- **Nullable enabled, no `!`** outside tests.
- **`IReadOnlyList<T>`** across a boundary, never `List<T>`. "None" is an empty list.
- **`var`** when the type is obvious from the right-hand side; explicit otherwise.
- **Pattern matching and `switch` expressions** over `if` chains on a discriminator. A `switch`
  on an enum has no `_` arm that silently allows: the default arm throws or refuses.
- **Async all the way.** `Async` suffix, `CancellationToken ct` last and forwarded to every
  awaited call. No `async void`, no `.Result`, no `.Wait()`.
- **No magic numbers or strings.** A limit, a header name, an endpoint path or a vendor error
  name is a documented `const`. Closed value sets are enums, not string literals.
- **Money is integer minor units** inside the plugin. Conversion to the vendor's decimal text
  happens in one place, in the Domain, with a test.
- **Logging is structured.** `ILogger<T>`; message templates with named placeholders; never
  string interpolation; never a credential, a token, a card detail or a vendor response body.
- **Exceptions are for faults.** A vendor refusal becomes a typed exception carrying a short
  code and the HTTP status, never the response body. No `catch (Exception)` that swallows.
- **Time comes from `TimeProvider`**, never `DateTime.UtcNow`, so tests control it.
- **Randomness for anything secret** comes from `RandomNumberGenerator`.

## One type per file

One type per file, the file named after the type, the folder equal to the namespace
([plugin.md](plugin.md) shows the layout). No `Helpers/`, `Utils/` or `Misc/` folder: a folder
named for a kind of file collects everything and explains nothing.

## `.editorconfig`

The repository carries the house `.editorconfig`; do not edit it in a feature change. It sets
`end_of_line = lf`, four-space indentation for C#, file-scoped namespaces and usings outside the
namespace as errors, unused usings as errors, and the documentation and brace rules above.
