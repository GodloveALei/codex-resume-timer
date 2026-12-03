internal sealed class UiText
{
    internal static bool English { get; set; }

    private readonly string chinese;
    private readonly string english;

    internal UiText(string chinese, string english)
    {
        this.chinese = chinese;
        this.english = english;
    }

    internal string Text { get { return English ? english : chinese; } }

    internal static string Get(string chinese, string english)
    {
        return English ? english : chinese;
    }

    public static implicit operator UiText(string text)
    {
        return new UiText(text, text);
    }
}
