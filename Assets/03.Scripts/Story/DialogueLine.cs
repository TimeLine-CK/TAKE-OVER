public readonly struct DialogueLine
{
    public int Index { get; }
    public string Scene { get; }
    public string Character { get; }
    public string Text { get; }

    public DialogueLine(int index, string character, string text, string scene = "")
    {
        Index = index;
        Scene = scene;
        Character = character;
        Text = text;
    }
}
