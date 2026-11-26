using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.KiriKiri.Text;
using Vnt.KiriKiri.Tjs;

namespace Vnt.KiriKiri.Tests;

[TestClass]
public sealed class TjsScriptFormatTests
{
    private const string Path = "system/Menus.tjs";
    private static readonly GameProfile Profile = new(new JsonObject());
    private readonly TjsScriptFormat _format = new();

    /// <summary>
    /// A script in the style of the first test game's system scripts (dev-docs/games/beyond-clouds.md): menu items, captions,
    /// questions, a picture-dialog table keyed by question, and the Japanese that's never shown. Line breaks are made
    /// "\n" explicitly, since Git may check this file out with "\r\n".
    /// </summary>
    private static readonly string Script = ScriptText.ReplaceLineEndings("\n");

    private const string ScriptText = """
        // メニュー "引用符" in a comment
        menu.add(this.systemMenu = new KAGMenuItem(this, "システム(&S)", 0, "", false));
        systemMenu.add(new KAGMenuItem(this, auto ? "次の選択肢/未読まで進む(&F)" : "次の選択肢まで進む(&F)", 0, onSkip, false));
        conf.caption = "システム設定(&O)";
        var items = %[ name:"saveMenu", caption:"セーブ(&S)", exp:"SystemAction._save()" ];
        askYesNo("終了しますか？", "確認", onCloseYes);
        System.inform("保存しました\n次へ進みます");
        /* 入れ子 /* "閉じない */ 'まだ' */ var x = 1;
        dm("デバッグ表示");
        throw new Exception("エラー:" + name);
        var map = %[ "終了しますか？" => "AskExit" ];
        if (name == "通常") x = /"[^"]*"/.test(s) ? "見えない" : 2;
        caption = "English only";
        var title = "スキップ中:%s".sprintf(n);
        var hint = @"${name}の%d枚目\t";
        """;

    private static byte[] Utf16(string text) => KiriKiriText.Encode(text);

    private IReadOnlyList<TextUnit> Extract(string text) => _format.Extract(Path, Utf16(text), Profile);

    [TestMethod]
    public void CanHandle_TjsFiles()
    {
        Assert.IsTrue(_format.CanHandle("system/MainWindow.tjs"));
        Assert.IsTrue(_format.CanHandle("CUSTOM.TJS"));
        Assert.IsFalse(_format.CanHandle("scenario/first.ks"));
    }

    [TestMethod]
    public void Extract_FindsOnlyTheTextThePlayerSees()
    {
        IReadOnlyList<TextUnit> units = Extract(Script);

        CollectionAssert.AreEqual(
            new[]
            {
                "システム(&S)", "次の選択肢/未読まで進む(&F)", "次の選択肢まで進む(&F)", "システム設定(&O)", "セーブ(&S)",
                "終了しますか？", "確認", "保存しました\n次へ進みます", "{$name}の{%d}枚目{\\t}",
            },
            units.Select(u => u.Source).ToArray(),
            "Comments, debug messages, exceptions, keys, English, pieces of expressions and regular expressions are left out.");
        CollectionAssert.AreEqual(
            new[] { "menu item", "menu item", "menu item", "caption", "caption", "yes/no question", "yes/no question", "message box", "tooltip" },
            units.Select(u => u.Context.Note).ToArray());
        Assert.IsTrue(units.All(u => u.Kind == TextKind.System));
        Assert.IsTrue(units.All(u => u.Speaker is null));
    }

    [TestMethod]
    public void Extract_IdsFollowTheLineAndEveryLiteralOnIt()
    {
        IReadOnlyList<TextUnit> units = Extract(Script);

        Assert.AreEqual(Path + "#2.0", units[0].Id, "The first literal on line 2.");
        Assert.AreEqual(Path + "#3.0", units[1].Id);
        Assert.AreEqual(Path + "#3.1", units[2].Id);
        Assert.AreEqual(Path + "#5.1", units[4].Id, "\"saveMenu\" is literal 0 on its line, though it isn't offered.");
        Assert.AreEqual(2, units[0].Context.Line);
        CollectionAssert.AreEqual(Enumerable.Range(1, units.Count).ToArray(), units.Select(u => u.Context.Order).ToArray());
    }

    [TestMethod]
    public void FindLookupKeys_FindsKeysComparisonsAndCases()
    {
        const string text = """
            var map = %[ "終了しますか？" => "AskExit", ask:"見える" ];
            yesnoMap["セーブしますか？"] = "AskSave";
            switch (x) { case "目": break; }
            if ("通常" == name || name != "眉") {}
            var list = [ "瑛莉", "美奈" ];
            """;

        IReadOnlyCollection<string> keys = _format.FindLookupKeys(Path, Utf16(text.ReplaceLineEndings("\n")));

        CollectionAssert.AreEquivalent(new[] { "終了しますか？", "セーブしますか？", "目", "通常", "眉" }, keys.ToArray());
    }

    [TestMethod]
    public void Inject_WithoutTranslations_ReturnsTheScriptUnchanged()
    {
        byte[] original = KiriKiriText.ShiftJis.GetBytes(Script);

        byte[] result = _format.Inject(Path, original, new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames), Profile);

        Assert.AreSame(original, result);
    }

    [TestMethod]
    public void Inject_WritesTranslationsWithTjsEscapes()
    {
        IReadOnlyList<TextUnit> units = Extract(Script);
        var translations = new Dictionary<string, string>
        {
            [units[0].Id] = "&System",
            [units[3].Id] = "Say \"hi\" \\ bye",
            [units[7].Id] = "Saved.\nOn we go.",
            [units[8].Id] = "Picture {%d} of {$name}, Q&A ${{x}}{\\t}",
        };

        byte[] patched = _format.Inject(Path, KiriKiriText.ShiftJis.GetBytes(Script), new PatchContent(translations, PatchContent.NoNames), Profile);

        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xFE }, patched[..2], "Written as UTF-16 with a byte order mark.");
        string text = KiriKiriText.Decode(patched).Text;
        StringAssert.Contains(text, "new KAGMenuItem(this, \"&System\", 0, \"\", false)");
        StringAssert.Contains(text, "conf.caption = \"Say \\\"hi\\\" \\\\ bye\";");
        StringAssert.Contains(text, "System.inform(\"Saved.\\nOn we go.\");");
        StringAssert.Contains(text, "var hint = @\"Picture %d of ${name}, Q\\&A \\${x}\\t\";", "In @\"…\" strings, & and $ are escaped.");

        // Read back, the literals give the translations exactly. English holds no Japanese, so Extract leaves it out.
        Assert.AreEqual("Say \"hi\" \\ bye", TjsScriptFormat.ToSource("Say \\\"hi\\\" \\\\ bye", embeddable: false));
        Assert.AreEqual("Saved.\nOn we go.", TjsScriptFormat.ToSource("Saved.\\nOn we go.", embeddable: false));
        Assert.AreEqual("Picture {%d} of {$name}, Q&A ${{x}}{\\t}", TjsScriptFormat.ToSource("Picture %d of ${name}, Q\\&A \\${x}\\t", embeddable: true));

        IReadOnlyList<TextUnit> after = _format.Extract(Path, patched, Profile);
        CollectionAssert.AreEqual(
            units.Where((_, i) => i is not (0 or 3 or 7 or 8)).Select(u => (u.Id, u.Source)).ToArray(),
            after.Select(u => (u.Id, u.Source)).ToArray(),
            "Untranslated text stays where it was, with the same IDs.");
    }

    [TestMethod]
    public void Inject_KeepsTheQuoteOfSingleQuotedStrings()
    {
        const string text = "x.caption = '閉じる';\n";
        TextUnit unit = Extract(text).Single();

        byte[] patched = _format.Inject(Path, Utf16(text), new PatchContent(new Dictionary<string, string> { [unit.Id] = "Don't close" }, PatchContent.NoNames), Profile);

        Assert.AreEqual("x.caption = 'Don\\'t close';\n", KiriKiriText.Decode(patched).Text);
    }

    [TestMethod]
    public void Templates_InPlainStrings_ArePlaceholdersToo()
    {
        // The second test game fills this caption in later (sysscn/embfontloader.tjs).
        const string text = "function f(caption = \"「${name}」のライセンス\") {}\n";
        TextUnit unit = Extract(text).Single();
        Assert.AreEqual("「{$name}」のライセンス", unit.Source);

        byte[] patched = _format.Inject(Path, Utf16(text), new PatchContent(new Dictionary<string, string> { [unit.Id] = "{$name} licence" }, PatchContent.NoNames), Profile);

        Assert.AreEqual("function f(caption = \"${name} licence\") {}\n", KiriKiriText.Decode(patched).Text);
    }

    [TestMethod]
    public void Extract_LeavesOutExpressionsAPlaceholderCantShow()
    {
        Assert.AreEqual(0, Extract("x.caption = @\"${a[\"b\"]}の名前\";\n").Count, "An expression with quotes can't be a placeholder.");
        Assert.AreEqual(0, Extract("x.caption = \"閉じない;\n").Count, "A string not closed on its line.");
    }

    [TestMethod]
    public void Extract_CompiledScriptsHaveNoText()
    {
        Assert.AreEqual(0, _format.Extract(Path, "TJS2100\0\u0001\u0002"u8.ToArray(), Profile).Count);
        Assert.AreEqual(0, _format.FindLookupKeys(Path, "TJS2100\0"u8.ToArray()).Count);
    }

    [TestMethod]
    public void Extract_ReadsShiftJisAndWindowsLineEndingsTheSame()
    {
        IReadOnlyList<TextUnit> utf16 = Extract(Script);
        IReadOnlyList<TextUnit> shiftJis = _format.Extract(Path, KiriKiriText.ShiftJis.GetBytes(Script.ReplaceLineEndings("\r\n")), Profile);

        CollectionAssert.AreEqual(utf16.Select(u => u.Id).ToArray(), shiftJis.Select(u => u.Id).ToArray());
        CollectionAssert.AreEqual(utf16.Select(u => u.Source).ToArray(), shiftJis.Select(u => u.Source).ToArray());
    }

    [TestMethod]
    public void TranslationRules_ExplainInterfaceLinesAndShortcutKeys()
    {
        Assert.IsTrue(_format.TranslationRules.Any(r => r.Contains("\"kind\": \"system\"", StringComparison.Ordinal)));
        Assert.IsTrue(_format.TranslationRules.Any(r => r.Contains("(&S)", StringComparison.Ordinal)));
    }
}
