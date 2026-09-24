namespace EftUnlock.Infrastructure;

public enum GameMode
{
    RegularPvp,
    SeasonalPvp,
    Pve
}

public static class GameModes
{
    public const string Regular = "regular";
    public const string Seasonal = "pvp-season";
    public const string Pve = "pve";

    public static readonly GameMode[] All = [GameMode.RegularPvp, GameMode.SeasonalPvp, GameMode.Pve];

    public static string ToSourceValue(this GameMode mode) => mode switch
    {
        GameMode.RegularPvp => Regular,
        GameMode.SeasonalPvp => Seasonal,
        GameMode.Pve => Pve,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unsupported game mode.")
    };

    public static bool TryParse(string? value, out GameMode mode)
    {
        switch (value)
        {
            case null or "" or Regular:
                mode = GameMode.RegularPvp;
                return true;
            case Seasonal:
                mode = GameMode.SeasonalPvp;
                return true;
            case Pve:
                mode = GameMode.Pve;
                return true;
            default:
                mode = default;
                return false;
        }
    }
}
