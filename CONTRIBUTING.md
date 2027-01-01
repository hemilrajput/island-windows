# Contributing

Bug reports, ideas and pull requests are welcome.

## Report a problem

Open an issue with your Windows version, the number of displays, their scaling, and the steps. Remove private things from screenshots first: window titles, messages, names and paths. Report security problems privately, as [SECURITY.md](SECURITY.md) says.

## Change the code

1. You need Windows 11 x64 and the .NET 10 SDK.
2. Build and test:

   ```powershell
   dotnet build Island.slnx
   dotnet test tests/Island.Core.Tests
   dotnet test tests/Island.Windows.Tests
   ```

   The Windows tests open real windows, so run them on a signed-in desktop.
3. Read [AGENTS.md](AGENTS.md) for the code conventions and the rules for several displays. They apply to people too.
4. Add a test for what you change, and keep the documents in step with it.

Use made-up data in tests and pictures. Everything that reads personal data or uses the network stays off until the user turns it on.

Your contributions are licensed under the [MIT License](LICENSE).
