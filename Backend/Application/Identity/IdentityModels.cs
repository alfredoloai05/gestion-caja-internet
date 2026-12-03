namespace Caja;

public sealed record LoginInput(string Username, string Password);
public sealed record ForgotInput(string Username);
public sealed record ResetInput(string Token, string Password);
public sealed record CreateUserInput(string Username, string Password, string Role, string Identification, string Email);
public sealed record EditUserInput(string Username, string Role, string Identification, string Email);
public sealed record StatusInput(string Status);
public sealed record PublicUser(int Id, string Username, string Role, string Status, string Identification, string Email, int? CreatedBy);
public sealed record MenuEntry(string Label, string Path);
internal sealed record IdentityProfile(PublicUser User, IReadOnlyList<MenuEntry> Menu)
{
    public IEnumerable<string> Permissions => Menu.Select(option => option.Path);
}

internal sealed record LoginResult(string Token, PublicUser User, IReadOnlyList<MenuEntry> Menu)
{
    public IEnumerable<string> Permissions => Menu.Select(option => option.Path);
}

internal sealed record MenuOption(string Role, string Path, string Label, int Position, bool Active);
public sealed record UpdateMenuInput(string Path, string Label, int Position, bool Active);
