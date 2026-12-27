# Contributing

Thanks for helping improve Yamb.

## Workflow

1. Fork the repository and create a branch from `main`.
2. Keep changes focused. One bug or one feature per pull request.
3. Run the checks locally before opening a PR:

   ```powershell
   dotnet restore YambGame.sln
   dotnet build YambGame.sln -c Release --no-restore
   dotnet test YambGame.sln -c Release --no-build
   powershell -ExecutionPolicy Bypass -File tools/wpf-e2e-test.ps1
   ```

4. Add or update tests for every rule change in `Yamb.Domain`.
5. Update `CHANGELOG.md` when the change is user-visible.

## Rules

- Game rules belong in `Yamb.Domain`, never in the UI.
- If you change help text, verify it against `ScoringEngine` and `ColumnValidator`.
- Never run the E2E script against real user data; it uses `YAMB_DATA_DIR` automatically.
- Preserve Serbian as the default language and keep English translations in sync.

## License

By contributing, you agree that your contributions are licensed under the **GNU General Public License v3.0 or later** (`GPL-3.0-or-later`), the same license as the project. No separate contributor license agreement is required.

## Commit messages

Use short imperative messages, for example:

- `Fix Full House maximum in help text`
- `Add full-game integration tests`
