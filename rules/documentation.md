# Documentation: every member, written with the code

> **Required for everything. No exceptions by access modifier, by layer or by project.**

Code arrives documented or it is not finished. This applies to new files and to every file you
edit. It is not a follow-up pass and not something a reviewer adds.

## XML docs on all members

**Every** class, record, struct, interface, enum, enum value, delegate, constructor, method,
property, field, event and operator gets `/// <summary>`. Public, internal, protected and
**private**. **The test project is included**: a test method's summary is its scenario in one
sentence.

| Member | Required tags |
|---|---|
| Class, record, interface, struct | `<summary>`; `<typeparam>` for each type parameter |
| Method | `<summary>`, `<param>` for each parameter, `<returns>` when non-void, `<exception cref>` for each exception the body can throw on purpose |
| Constructor | `<summary>`, `<param>` for each parameter |
| Positional record | `<param>` lines on the record, one per positional parameter |
| Property, field, constant | `<summary>`, including units and the shape of the value |
| Enum value | `<summary>` |
| Interface implementation | `/// <inheritdoc/>`; the interface carries the whole contract |
| Test method | `<summary>` stating the scenario and the expected outcome |

A `<param>` that repeats the parameter name (`<param name="city">City</param>`) is not
documentation. Say what the value is for, its units, its vocabulary (`"sandbox"`, `"live"`) and
what null means.

```csharp
/// <summary>Reads the <c>mode</c> setting; an empty one means the sandbox, so a half-configured plugin moves no real money.</summary>
/// <returns>The mode.</returns>
/// <exception cref="InvalidOperationException">The setting holds something other than <c>sandbox</c> or <c>live</c>.</exception>
private Mode ConfiguredMode()
{
    // ...
}
```

## Inline comments: the reason, never the mechanism

A doc comment says what a thing is for. An inline comment exists only to state what the code
cannot: why this order, why this limit, which bank behaviour it works around, which bug it
prevents. Forbidden: comments that restate the next line, narrate the change history, or
describe a vendor behaviour that has not been checked. A guess about the vendor's API belongs in
the README under "Assumptions to verify in the sandbox", not in a comment written as fact.

## Enforcement

`Directory.Build.props` turns warnings and braces into build errors:

```xml
<GenerateDocumentationFile>true</GenerateDocumentationFile>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors>
<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
```

`.editorconfig` sets `CS1591` (missing documentation on a public member) to an error. Members that are not public,
and tests, are not checked by the build: a missing summary on one is found in review and sent back exactly like a
missing one on a public member.

## Editing an existing file

If the member you touch has no doc comment, add one. Leave the rest of the file alone: a
documentation sweep is its own change, not a rider on a bug fix.
