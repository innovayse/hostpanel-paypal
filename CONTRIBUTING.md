# Contributing

This repository is private and maintained by Innovayse. Changes come as a branch and a pull
request reviewed by a maintainer.

Before the first edit, read the files in [rules/](rules/README.md): the README, then
[plugin.md](rules/plugin.md), then the rule for the part you touch
([documentation](rules/documentation.md), [code style](rules/code-style.md),
[testing](rules/testing.md), [naming](rules/naming.md)).

The short version:

- Every C# member is documented, private ones and tests included, and every block has braces.
- A change comes with its tests, in the same pull request.
- Layers point inward only: Domain, Application, Infrastructure.
- Build and test in a container with the repository's `.editorconfig`; warnings are errors.
- Never commit a key, a token, a real merchant credential or a vendor response containing one.
- Commit messages and pull request text are plain sentences.

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
