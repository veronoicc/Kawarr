# How to Contribute

- Build: `dotnet build src/Kawarr.sln`
- Test: `dotnet test src/Kawarr.sln --no-build --filter "TestCategory!=ManualTest&TestCategory!=WINDOWS&TestCategory!=IntegrationTest&TestCategory!=AutomationTest"`
- Frontend: `corepack yarn install --frozen-lockfile`, then `corepack yarn lint`, `corepack yarn stylelint`, `corepack yarn typecheck`, `corepack yarn build`
- Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/).
- Keep PRs small and focused, add tests, and make sure you understand every line you submit.
