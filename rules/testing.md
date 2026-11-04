# Testing

> **Required:** every member documented (tests included), every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md)

A change is finished when its tests exist and pass in the container. Tests are written with the
code, in the same change.

## The test project

`tests/Innovayse.Hostpanel.Plugins.<Name>.Tests` mirrors `src/`: `Domain/`, `Application/`,
`Infrastructure/`, plus `Architecture/` and `Support/` (fakes and sample payloads). xUnit.

| Folder | Tests | Against |
|---|---|---|
| `Domain/` | every rule and value type: amounts, currencies, identifiers, status words | nothing, pure |
| `Application/` | the gateway through its public surface: create a payment, read a status, refund, handle a callback or webhook, configuration errors | a fake HTTP handler standing in for the vendor |
| `Infrastructure/` | the API client: authentication, retries, what a failure reveals, parsing of vendor payloads | a fake HTTP handler |
| `Architecture/` | the layer rules as assertions | the compiled assembly |
| root | `PluginManifestTests`: the shipped `plugin.json` is valid, its entry point resolves to a type implementing the SDK contract, every setting key is read by the code | the manifest copied beside the test assembly |

Test names are `Method_Scenario_Expectation`. Every test class and method carries an XML
summary.

## Rules

- **No network, ever.** A test never reaches a vendor, sandbox or not. The vendor is a fake
  `HttpMessageHandler` that records requests and replies with sample payloads.
- **No mocks of our own code.** Real classes run; only the outside (the HTTP handler, the
  clock) is replaced by a fake. A mocking library is not used.
- **Secrets never leak.** A test asserts that a credential, a token or a response body does not
  appear in an exception message or a log line.
- **Money is checked to the minor unit**, including the currencies with no decimals.
- **A webhook or callback without a valid signature is refused** and a test proves it.
- **Fixtures are synthetic.** No real merchant id, key, card number or payer data.

## Architecture test

`Architecture/LayerDependencyTests` reads the compiled assembly through reflection and fails
when:

- a Domain type references Application, Infrastructure, HTTP, configuration or logging types;
- an Application type other than the entry point references Infrastructure;
- an Infrastructure type references the entry point;
- a type lives outside the three layer namespaces.

The entry point (the `*PaymentGateway` class) is the one place that composes the layers.

## Running

Run the build and the tests inside a container with the repository's `.editorconfig` in the
build, never against a developer's mounted working tree:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```
