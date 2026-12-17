namespace MalumMenu;

public interface ITab
{
    string name { get; }
    void Draw();
}

// A tab that adds its own controls to the title row, next to its name (e.g. Logging's Lobbies / Players buttons)
public interface ITabHeader
{
    void DrawHeader();
}
