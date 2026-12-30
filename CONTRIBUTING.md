# How to contribute

Bug reports, fixes, features, documentation and tests are all welcome. This page takes you from a clone to a pull
request.

## Before you start

- **Looking for something to do?** Pick a
  [good first issue](https://github.com/grandnode/grandnode2/issues?q=is%3Aissue%20state%3Aopen%20label%3A%22good%20first%20issue%22).
- **A small fix** can go straight to a pull request.
- **A new feature or a larger change**: open an
  [issue](https://github.com/grandnode/grandnode2/issues/new/choose) or a
  [discussion](https://github.com/grandnode/grandnode2/discussions) first, so that we agree on the direction before
  you spend time on it.
- **A security vulnerability**: report it privately, as [SECURITY.md](SECURITY.md) says. Please don't open a public
  issue or pull request for it.

## Set up the project

1. Fork the repository on GitHub and clone your fork.
2. Create a branch from `develop`. Pull requests go to `develop`; `main` holds the released code.

   ```bash
   git clone https://github.com/<your-account>/grandnode2.git
   cd grandnode2
   git remote add upstream https://github.com/grandnode/grandnode2.git
   git fetch upstream
   git switch --no-track -c fix/short-description upstream/develop
   ```

   Name the branch `fix/...` for a fix and `feature/...` for a feature.
3. Build the whole solution and run the application: [docs/development.md](docs/development.md).

## Make the change

- Keep a pull request to one purpose. Leave out unrelated refactoring and formatting.
- Follow the closest existing code. `.editorconfig` sets the formatting; the conventions are in
  [`.ai/standards`](.ai/standards) and the things we don't accept in [`.ai/constraints.md`](.ai/constraints.md).
  They are written for people as well as for AI agents.
  More guides are on [grandnode.com/developers](https://grandnode.com/developers).
- Texts that users see are translation resources, not strings in the code.
- After a change under `vueapp/src`, `wwwroot/theme/css` or `adminapp/src`, rebuild the frontend and commit the
  generated bundles together with the source. CI rebuilds them and fails when they differ. The commands are in
  [Building the frontend](docs/development.md#building-the-frontend).

## Test it

The tests need a MongoDB server on `localhost:27017`; the container from
[docs/development.md](docs/development.md#running-locally) is enough. To use another server, set `MONGO_URI`. Leave
the database name out of it: each test project then creates a database of its own and removes it afterwards.

```bash
# the test project of the code you changed
dotnet test src/Tests/Grand.Business.Catalog.Tests

# everything, before you open the pull request
dotnet test GrandNode.slnx
```

A bug fix comes with a test that fails without it. New behavior comes with tests in the matching project under
`src/Tests`.

For the admin panel frontend, run `npm run lint` and `npm test` in `src/Web/Grand.SharedUIResources/adminapp`; for
the storefront, `npm run lint` in `src/Web/Grand.Web/vueapp`.

## Open the pull request

1. Push the branch to your fork and open a pull request to `develop`.
2. Fill in every section of the template. Describe the problem and how to reproduce it, and list testing steps that
   somebody else can follow.
3. Check that the CI checks pass. They build the solution, run the tests and compare the frontend bundles.
4. A maintainer reviews the change and merges it or suggests improvements. Push the corrections to the same branch.

Questions? Ask in [Discussions](https://github.com/grandnode/grandnode2/discussions); [SUPPORT.md](SUPPORT.md) lists
the other places. Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md).
