# Rules for this plugin

> ## Required for everything
>
> 1. **Documentation on every member.** XML docs (`/// <summary>`) on every C# type and member:
>    public, internal, protected, **private**, tests included. Inline comments wherever the
>    reason for the code is not visible from the code itself.
> 2. **Braces on every block.** `if`, `else`, `for`, `foreach`, `while`, `do`, `using`, `lock`,
>    `try`, `catch`, `finally`: always `{ }`, never a bare statement. A build error.
> 3. **Tests come with the code.** A behaviour without a test, a layer rule without an
>    architecture test, is not finished.
>
> Undocumented, brace-less or untested code is unfinished code and will be sent back. It is
> written with the code, never as a follow-up pass.
> See [documentation.md](documentation.md), [code-style.md](code-style.md), [testing.md](testing.md).

House rules for anyone, human or AI agent, changing code in this repository. This repository
holds one Hostpanel plugin, published by Innovayse. [plugin.md](plugin.md) says what a plugin
package is, how it is built and how it is signed.

## The rules

| File | What it says |
|---|---|
| [plugin.md](plugin.md) | the plugin package, the manifest, what a plugin may and may not do, signing and release |
| [documentation.md](documentation.md) | XML docs on all members, inline comments carry the reason, enforcement |
| [code-style.md](code-style.md) | braces everywhere, explicit constructors, async and `ct`, logging, `.editorconfig` |
| [testing.md](testing.md) | the test project, what is tested, no network, the architecture test |
| [naming.md](naming.md) | C# names, JSON wire names, the plugin id and setting keys |

Where two rules disagree, the narrower one wins.

## The short version

1. Do not commit or push unless asked.
2. Layers: Domain, Application, Infrastructure. Dependencies point inward only.
3. One type per file, the file named after the type, the folder equal to the namespace.
4. Every member documented, every block braced, every behaviour tested.
5. No secret, token or response body in a log line or an error message.
6. Nothing in this repository names another company's product or an internal system.
7. Build and test inside a container, with the repository's `.editorconfig` in the build.
