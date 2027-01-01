using Dream.Multiplayer.Protocol;
using Dream.Rendering.Ui.Panels;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// The scene's chat, filled as a message from the server fills it.
internal static class ChatBox
{
    public static ChatHudState Of(Stage stage) =>
        stage.Late.Get<ChatHudState>(stage.Late.Get(stage.Scene, "_chatInput")!, "State");

    public static void Say(Stage stage, string text) => Of(stage).AddServerMessage(ChatChannel.Say, "Tess", text);

    public static void Open(Stage stage, bool open)
    {
        Of(stage).Typing = open;

        // A fade of at most 0.5 s is over by then.
        stage.Step(40);
    }
}
