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
                "終了しますか？", "確認", "保存しました\n次へ進みます", "スキップ中:{%s}", "{$name}の{%d}枚目{\\t}",
            },
            units.Select(u => u.Source).ToArray(),
            "Comments, debug messages, exceptions, keys, English, pieces of expressions and regular expressions are left out; a format string is its value.");
        CollectionAssert.AreEqual(
            new[] { "menu item", "menu item", "menu item", "caption", "caption", "yes/no question", "yes/no question", "message box", "title", "tooltip" },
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
            [units[9].Id] = "Picture {%d} of {$name}, Q&A ${{x}}{\\t}",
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
            units.Where((_, i) => i is not (0 or 3 or 7 or 9)).Select(u => (u.Id, u.Source)).ToArray(),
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

    /// <summary>
    /// Question dialogs' messages, keyed Ask… or Done… (main/custom.tjs of the fourth test game, main/nocfchkdialog.tjs
    /// of the second), help lines and the flowchart's note for a scene not read yet. Not other names ending in "Text":
    /// the debug console's status line and the clipboard.
    /// </summary>
    [TestMethod]
    public void Extract_FindsQuestionMessagesAndHelpTexts()
    {
        const string text = """
            var replace = %[
            AskExit:      "終了します",
            DoneQSave:    "セーブしました",
            AskTitle:     "title",
            Asking:       "見えない",
            ];
            var messages = %[ "AskLoad" => "ロードしますか？" ];
            var _editHelpText = %[
                "edit"   => "編集するデータを指定してください",
            ];
            var helpText = "←ドロップしてロード";
            with (SystemConfig) { .scnChartUnseenText = "※未読シナリオです"; }
            statusText = "上が最新ログ";
            Clipboard.asText = "失敗しました";
            yesnoMap["セーブしますか？"] = "AskSave";
            """;

        IReadOnlyList<TextUnit> units = Extract(text.ReplaceLineEndings("\n"));

        CollectionAssert.AreEqual(
            new[] { "終了します", "セーブしました", "ロードしますか？", "編集するデータを指定してください", "←ドロップしてロード", "※未読シナリオです" },
            units.Select(u => u.Source).ToArray());
        CollectionAssert.AreEqual(
            new[] { "yes/no question", "message box", "yes/no question", "help text", "help text", "message" },
            units.Select(u => u.Context.Note).ToArray());
    }

    /// <summary>
    /// KAGEX's menus of system settings, as SINCLIENT's sysscn/Override.tjs builds its Screen menu: the caption of
    /// getSysArgRadioMenu and getSysArgCheckMenuItem, and the caption part of each "value:caption" option of the radio
    /// menu's list. Not the names and tags around them, not a separator, and not a list that isn't the fifth argument.
    /// </summary>
    private const string SysArgMenus = """
        getSysArgRadioMenu("fullScrResMenu", "フルスクリーン時解像度(&R)", "fsres:fszoom", true, [
            "*auto       :自動設定(&A)",
            "nochange    :解像度を変えない(&O)",
            "-",
            "middle:中間で拡大：カットして黒帯(&M):fullScrResMiddleMenuItem:2",
            %[  name:"middleZoomPercentMenuItem", caption:"拡大割合指定(&Z)", exp:"inputMiddleZoomPercent()" ],
            ]),
        getSysArgCheckMenuItem("smoothZoomMenuItem", "拡大時スムージング(&T)", "smoothzoom", true, "yes"),
        other("名前", [ "a:見えない" ]);
        """;

    [TestMethod]
    public void Extract_FindsKagexSystemSettingMenus()
    {
        IReadOnlyList<TextUnit> units = Extract(SysArgMenus.ReplaceLineEndings("\n"));

        CollectionAssert.AreEqual(
            new[] { "フルスクリーン時解像度(&R)", "自動設定(&A)", "解像度を変えない(&O)", "中間で拡大：カットして黒帯(&M)", "拡大割合指定(&Z)", "拡大時スムージング(&T)" },
            units.Select(u => u.Source).ToArray());
        CollectionAssert.AreEqual(
            new[] { "menu item", TjsScriptFormat.OptionNote, TjsScriptFormat.OptionNote, TjsScriptFormat.OptionNote, "caption", "menu item" },
            units.Select(u => u.Context.Note).ToArray());
        Assert.AreEqual(Path + "#5.0", units[3].Id, "An option's ID is its literal's, like any other.");
    }

    [TestMethod]
    public void Inject_KeepsAnOptionsValueNameAndSpacing()
    {
        IReadOnlyList<TextUnit> units = Extract(SysArgMenus.ReplaceLineEndings("\n"));
        var translations = new Dictionary<string, string>
        {
            [units[2].Id] = "Keep 解像度 \"&O\"",
            [units[3].Id] = "Zoom Halfway：Cut and Bars(&M)",
        };

        string text = KiriKiriText.Decode(_format.Inject(Path, Utf16(SysArgMenus.ReplaceLineEndings("\n")), new PatchContent(translations, PatchContent.NoNames), Profile)).Text;

        StringAssert.Contains(text, "\"nochange    :Keep 解像度 \\\"&O\\\"\",");
        StringAssert.Contains(text, "\"middle:Zoom Halfway：Cut and Bars(&M):fullScrResMiddleMenuItem:2\",");
        CollectionAssert.AreEqual(
            units.Select(u => (u.Id, translations.GetValueOrDefault(u.Id, u.Source))).ToArray(),
            Extract(text).Select(u => (u.Id, u.Source)).ToArray(),
            "The options read back as their translations, with the same IDs (Japanese kept, so they're offered).");
    }

    /// <summary>Nikuniku's sysscn/Override.tjs picks its options with conditional compilation inside the list.</summary>
    [TestMethod]
    public void Extract_FindsOptionsAmongConditionalCompilation()
    {
        const string text = """
            getSysArgRadioMenu("fullScrResMenu", "フルスクリーン時解像度(&R)", "fsres:fszoom", true, [
                @if (!kirikiriz)
                "*auto       :自動設定(&A)",
                @endif
                @if (kirikiriz)
                "*nochange    :解像度を変えない(&O)"
                @endif
                ]);
            """;

        CollectionAssert.AreEqual(
            new[] { "フルスクリーン時解像度(&R)", "自動設定(&A)", "解像度を変えない(&O)" },
            Extract(text.ReplaceLineEndings("\n")).Select(u => u.Source).ToArray());
    }

    [TestMethod]
    public void CheckTranslation_AnOptionCantHoldAColon()
    {
        TextUnit option = Extract(SysArgMenus.ReplaceLineEndings("\n"))[2];
        TextUnit caption = Extract(SysArgMenus.ReplaceLineEndings("\n"))[0];

        Assert.AreEqual(1, _format.CheckTranslation(option, "Resolution: Keep(&O)").Count, "The game would split it at the colon.");
        Assert.AreEqual(0, _format.CheckTranslation(option, "Keep the Resolution(&O)").Count);
        Assert.AreEqual(0, _format.CheckTranslation(caption, "Full Screen: Resolution(&R)").Count, "A caption isn't split.");
    }

    /// <summary>
    /// A value made only of literals joined with "+" is one line (SINCLIENT's sysscn/Override.tjs, line 784): its
    /// translation goes in the first literal and the others are emptied, so only string literals change.
    /// </summary>
    [TestMethod]
    public void JoinedLiterals_AreOneLine_AndKeepTheirPlus()
    {
        const string text = """
            .disableWindowResizeMenuItem.caption = @"${dw} x ${dh} で固定" + "(&F)";
            x.caption = "「" + name + "」を開く";
            y.caption = "表示" + @"${n}件";
            throw new Exception("エラー:" + "見えない");
            """;

        TextUnit unit = Extract(text.ReplaceLineEndings("\n")).Single();
        Assert.AreEqual(("system/Menus.tjs#1.0", "{$dw} x {$dh} で固定(&F)", "caption"), (unit.Id, unit.Source, unit.Context.Note));

        string patched = KiriKiriText.Decode(_format.Inject(Path, Utf16(text.ReplaceLineEndings("\n")),
            new PatchContent(new Dictionary<string, string> { [unit.Id] = "Fixed at {$dw} x {$dh} 固定(&F)" }, PatchContent.NoNames), Profile)).Text;

        StringAssert.StartsWith(patched, ".disableWindowResizeMenuItem.caption = @\"Fixed at ${dw} x ${dh} 固定(\\&F)\" + \"\";\n");
        Assert.AreEqual(("system/Menus.tjs#1.0", "Fixed at {$dw} x {$dh} 固定(&F)"), Extract(patched).Select(u => (u.Id, u.Source)).Single());
    }

    /// <summary>
    /// KAGEX's error messages for saves and system data (system/MainWindow.tjs's _errorInformMessageMap): the values,
    /// and what the functions in it return. A text a variable holds when the same block shows it (SINCLIENT's
    /// sysscn/exmenuintf.tjs and sysscn/Override.tjs), but not one it also compares, one it never shows, or one starting
    /// with a key the game looks up (Nikuniku's "InfoApplyOnRestart:…"). And the yes/no dialog's buttons.
    /// </summary>
    [TestMethod]
    public void Extract_FindsErrorMessagesShownTextAndButtons()
    {
        const string text = """
            var _errorInformMessageMap = %[
            savefail: "ファイルに保存できません",
            loadexception: %[ exp:function(mes) { return @"栞を読み込めません(${mes})"; } ],
            readonly:  %[ message:"書き込めません", caption:"Warning" ],
                ];
            function onSaveFailed(reason) {
                var text = @"保存に失敗しました。\n(${reason})";
                var cap = "Error:"+System.title;
                return WIN32Dialog.messageBox(kag, text, cap, 0) == 1;
            }
            function changed(info) {
                var mes = "設定は再起動後に有効となります";
                mes = info.changed if (info.changed != "");
                System.inform(mes);
                var key = "通常";
                if (info.name == key) System.inform(key);
                var keyed = "InfoApplyOnRestart:再起動後に有効です";
                System.inform(keyed);
                var log = "見えない";
                dm(log);
            }
            add(yesButton = createButton("はい", x, y));
            """;

        IReadOnlyList<TextUnit> units = Extract(text.ReplaceLineEndings("\n"));

        CollectionAssert.AreEqual(
            new[] { "ファイルに保存できません", "栞を読み込めません({$mes})", "書き込めません", "保存に失敗しました。\n({$reason})", "設定は再起動後に有効となります", "はい" },
            units.Select(u => u.Source).ToArray());
        CollectionAssert.AreEqual(
            new[] { "message box", "message box", "message", "message box", "message box", "button" },
            units.Select(u => u.Context.Note).ToArray());
    }

    /// <summary>
    /// KAGEX's settings: the speed samples of the settings screen (SINCLIENT's main/custom.tjs, Nikuniku's
    /// main/default.tjs), the About box's version line, a setting's notice (but not Nikuniku's, which starts with a key),
    /// the movie-quality menu, the font dialog's hint, status line, tag, title, prompt and buttons, the zoom dialog's
    /// box asking for a value, and the labels of the dialogs built in sysscn/exmenuintf.tjs, a format string included.
    /// </summary>
    [TestMethod]
    public void Extract_FindsKagexDialogsSamplesAndNotices()
    {
        const string text = """
            var textSpeedSample1 = "メッセージの\nサンプルです。";
            var aboutDialogConfig = %[ title:"バージョン情報", versionstring:"「${global.System.title}」version ${global.software_version}" ];
            var info = %[
                contfreq: %[ type:"Integer", changed:"設定は即座に反映されない場合があります" ],
                vsync: %[ type:"String", changed:"InfoApplyOnAfter:再起動後に有効です" ],
                ];
            var config = %[ menu:"ムービー画質", auto:%[ menu:"自動：自動選択" ] ];
            var opt = %[ comment:"詳細情報ボタンで確認してください" ];
            preRendTag = "[組み込み] " if (preRendTag === void);
            var dlg = new MyNoticeTextDialog(%[ status:@"${info.name}の${tagINF}" ]);
            var tagNG = getConfigText("FontDialogCancel", "キャンセル");
            var sel = selectFontDoUserSelect(flags, "フォントの選択", "フォントを選択してください", sample);
            var update = System.inputString("拡大割合指定", "0(内接)～100(外接)を入力", now);
            addTrackBar("拡大率", "track", ox, oy, 40, 140, "内接", "外接");
            add(AutoCheckBox("プレビュー", "preview", ox, oy+25, 100, 12));
            add(RText("ボタン%2d".sprintf(i+1),, ox, y+lp, lw, lh));
            add(PushButton("閉じる", IDCANCEL, 0, 0, 50, 15));
            var flag = "見えない".sprintf(1);
            """;

        IReadOnlyList<TextUnit> units = Extract(text.ReplaceLineEndings("\n"));

        CollectionAssert.AreEqual(
            new[]
            {
                ("メッセージの\nサンプルです。", "sample text the settings screen shows at the chosen speed"),
                ("バージョン情報", "title"),
                ("「{$global.System.title}」version {$global.software_version}", "the About box's version line"),
                ("設定は即座に反映されない場合があります", "message box"),
                ("ムービー画質", TjsScriptFormat.OptionNote),
                ("自動：自動選択", TjsScriptFormat.OptionNote),
                ("詳細情報ボタンで確認してください", "hint"),
                ("[組み込み] ", "tag before the names of the fonts built into the game"),
                ("{$info.name}の{$tagINF}", "status line"),
                ("キャンセル", "text of the font dialog"),
                ("フォントの選択", "title of the font dialog"),
                ("フォントを選択してください", "prompt of the font dialog"),
                ("拡大割合指定", "title of a box that asks for text"),
                ("0(内接)～100(外接)を入力", "prompt of a box that asks for text"),
                ("拡大率", "label of a slider"),
                ("内接", "label at a slider's left end"),
                ("外接", "label at a slider's right end"),
                ("プレビュー", "check box"),
                ("ボタン{%2d}", "label"),
                ("閉じる", "button"),
            },
            units.Select(u => (u.Source, u.Context.Note)).ToArray());
    }

    /// <summary>
    /// KAGEX's gamepad dialog offers the keys a button can stand for from a list of "value:caption" options, held in
    /// bindList: only the captions are offered, and the values stay.
    /// </summary>
    [TestMethod]
    public void Extract_FindsTheOptionsOfTheGamepadList()
    {
        const string text = """
            var bindList = [
                "none:なし",
                "escape:ESCキー",
                ];
            var otherList = [ "a:見えない" ];
            """;

        IReadOnlyList<TextUnit> units = Extract(text.ReplaceLineEndings("\n"));

        CollectionAssert.AreEqual(new[] { "なし", "ESCキー" }, units.Select(u => u.Source).ToArray());
        Assert.IsTrue(units.All(u => u.Context.Note == TjsScriptFormat.OptionNote));
        string patched = KiriKiriText.Decode(_format.Inject(Path, Utf16(text.ReplaceLineEndings("\n")),
            new PatchContent(new Dictionary<string, string> { [units[1].Id] = "Esc Key" }, PatchContent.NoNames), Profile)).Text;
        StringAssert.Contains(patched, "\"escape:Esc Key\",");
    }

    /// <summary>
    /// A piece of a shown message joined to code with "+" (SINCLIENT's system/Initialize.tjs, line 310): offered, with
    /// the argument in its note, and written back alone. Not when the call isn't shown, and not when TJS joins literals
    /// without "+" (Meiki's system/MainWindow.tjs, line 1972), of which vnt offers none.
    /// </summary>
    [TestMethod]
    public void Extract_FindsAPieceOfAMessageJoinedWithCode()
    {
        const string text = """
            System.inform(System.title + "はすでに起動しています");
            System.inform("保存に失敗しました:" + e.message, "エラー");
            dm("デバッグ:" + e.message);
            System.inform("栞を読み込めないか、"
                "壊れています(" + e.message + ")");
            """;

        IReadOnlyList<TextUnit> units = Extract(text.ReplaceLineEndings("\n"));

        CollectionAssert.AreEqual(
            new[]
            {
                ("はすでに起動しています", "message box, a piece of: System.title + (this)"),
                ("保存に失敗しました:", "message box, a piece of: (this) + e.message"),
                ("エラー", "message box"),
            },
            units.Select(u => (u.Source, u.Context.Note)).ToArray());
        string patched = KiriKiriText.Decode(_format.Inject(Path, Utf16(text.ReplaceLineEndings("\n")),
            new PatchContent(new Dictionary<string, string> { [units[0].Id] = " is already running." }, PatchContent.NoNames), Profile)).Text;
        StringAssert.StartsWith(patched, "System.inform(System.title + \" is already running.\");\n");
    }

    private const string ChartPath = "main/scnchartdata.tjs";

    /// <summary>
    /// A scenario chart's data file, in the form of the fourth test game's main/scnchartdata.tjs: each scene's date,
    /// heading and summary, and the flowchart's chapters, box labels and choices. Line numbers matter for the IDs.
    /// </summary>
    private static readonly string Chart = """
        (const) %[
            "captions" => (const) %[
                "00_01" => (const) [
                    "８月３日",
                    "８月３日　昼"
                ],
                "00_01*start" => (const) [
                    "子供の頃を過ごした街に帰ってき",
                    "た。零は零のままだった。"
                ],
                "00_a" => (const) [
                    "After That",
                    "８月５日夜"
                ],
                "00_19*start" => (const) [
                    "他人の空似、だ。"
                ]
            ],
            "chain" => (const) %[
                "00_01*select" => (const) [
                    "rei_03*start1"
                ]
            ],
            "items" => (const) [
                (const) [
                    (const) %[
                        "name" => "８月３日",
                        "type" => "chapter"
                    ],
                    (const) %[
                        "comment" => "一つの\n終わり",
                        "id" => "00_01*start"
                    ],
                    (const) %[
                        "id" => "00_01*select",
                        "selects" => (const) [
                            "屋敷を歩く",
                            1,
                            "ベッドで休む",
                            2
                        ]
                    ]
                ]
            ],
            "routes" => (const) [
                "月影のシミュラクル"
            ]
        ]
        """.ReplaceLineEndings("\n");

    [TestMethod]
    public void Extract_FindsTheFlowchartsText()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(ChartPath, Utf16(Chart), Profile);

        CollectionAssert.AreEqual(
            new[]
            {
                ("#4.0", "８月３日", "flowchart date"),
                ("#5.0", "８月３日　昼", "flowchart heading (date and time of day), also a box label"),
                ("#8.0", "子供の頃を過ごした街に帰ってきた。零は零のままだった。", "flowchart scene summary, in a small box: break it into short lines"),
                ("#13.0", "８月５日夜", "flowchart heading (date and time of day), also a box label"),
                ("#16.0", "他人の空似、だ。", "flowchart scene summary, in a small box: break it into short lines"),
                ("#27.1", "８月３日", "flowchart chapter"),
                ("#31.1", "一つの\n終わり", "flowchart box label: a word or two"),
                ("#37.0", "屋敷を歩く", "flowchart choice"),
                ("#39.0", "ベッドで休む", "flowchart choice"),
            },
            units.Select(u => (u.Id[ChartPath.Length..], u.Source, u.Context.Note)).ToArray(),
            "A summary's lines are one, joined where the Japanese filled a line. Routes are looked up by their text.");
        Assert.AreEqual(0, _format.FindLookupKeys(ChartPath, Utf16(Chart)).Intersect(units.Select(u => u.Source)).Count(),
            "A summary of one line, (const) [\"…\"], isn't an index.");
    }

    [TestMethod]
    public void Extract_ReadsFlowchartDataOnlyInAChartsFile()
    {
        string notAChart = Chart.Replace("\"chain\"", "\"links\"", StringComparison.Ordinal);

        Assert.AreEqual(0, _format.Extract(ChartPath, Utf16(notAChart), Profile).Count);
    }

    [TestMethod]
    public void Inject_PutsASummaryInOneLiteral()
    {
        IReadOnlyList<TextUnit> units = _format.Extract(ChartPath, Utf16(Chart), Profile);
        var translations = new Dictionary<string, string>
        {
            [ChartPath + "#8.0"] = "I came back to the town\nof my childhood.",
            [ChartPath + "#31.1"] = "An\nEnding",
            [ChartPath + "#37.0"] = "Walk the mansion",
        };

        byte[] patched = _format.Inject(ChartPath, Utf16(Chart), new PatchContent(translations, PatchContent.NoNames), Profile);

        string text = KiriKiriText.Decode(patched).Text;
        StringAssert.Contains(text, "\"00_01*start\" => (const) [\n            \"I came back to the town\\nof my childhood.\"\n        ],\n",
            "The game joins a summary's lines with \"\\n\": one literal shows the same.");
        StringAssert.Contains(text, "\"comment\" => \"An\\nEnding\",");
        StringAssert.Contains(text, "\"Walk the mansion\",\n                    1,");
        CollectionAssert.AreEqual(
            units.Where(u => !translations.ContainsKey(u.Id)).Select(u => u.Source).ToArray(),
            _format.Extract(ChartPath, patched, Profile).Select(u => u.Source).ToArray());

        byte[] same = _format.Inject(ChartPath, Utf16(Chart), new PatchContent(units.ToDictionary(u => u.Id, u => u.Source), PatchContent.NoNames), Profile);
        Assert.AreEqual(Chart, KiriKiriText.Decode(same).Text, "The Japanese put back changes nothing.");
    }

    [TestMethod]
    public void TranslationRules_ExplainInterfaceLinesAndShortcutKeys()
    {
        Assert.IsTrue(_format.TranslationRules.Any(r => r.Contains("\"kind\": \"system\"", StringComparison.Ordinal)));
        Assert.IsTrue(_format.TranslationRules.Any(r => r.Contains("(&S)", StringComparison.Ordinal)));
    }

    private const string ViewerPath = "main/custom.tjs";

    /// <summary>
    /// A sprite viewer in the style of the fourth test game's (main/custom.tjs, dev-docs/games/tsukikage.md): it extends
    /// KAGEX's viewer and draws every button's name as text, outfits through drawDressText.
    /// </summary>
    private static readonly string Viewer = """
        class        CustomExtraCharaView extends ExtraCharaViewBase {
        	function CustomExtraCharaView { super.ExtraCharaViewBase(...); }
        	function drawDressText(lay, text) {
        		if (lay) drawFaceText(lay, text);
        	}
        	function drawFaceText(lay, text) {
        		with (lay) { var elm = %[ x:0, w:.width ]; drawTextKinsokuRect(lay, text, elm); }
        	}
        	function drawHelp(lay, text) { lay.drawText(0, 0, text); }
        	function drawPageText(lay, page) { lay.drawText(0, 0, page); }
        }
        function drawFaceText(lay, text) { lay.drawText(0, 0, text); }
        var help = %[ caption:"立ち絵鑑賞" ];
        """.ReplaceLineEndings("\n");

    [TestMethod]
    public void ShowsKeys_WhenTheSpriteViewerDrawsItsNamesAsText()
    {
        Assert.IsTrue(_format.CanShowKeys);
        Assert.IsTrue(_format.ShowsKeys(ViewerPath, Utf16(Viewer)));
        Assert.IsFalse(_format.ShowsKeys(ViewerPath, Utf16(Viewer.Replace("ExtraCharaViewBase", "ExCVUtil", StringComparison.Ordinal))),
            "Not the viewer.");
        Assert.IsFalse(_format.ShowsKeys(ViewerPath, Utf16(Viewer.Replace("lay, text)", "lay, name)", StringComparison.Ordinal))),
            "Its draw…Text functions don't take a text.");
        Assert.IsFalse(_format.ShowsKeys(Path, Utf16(Script)));
        Assert.IsFalse(_format.ShowsKeys(ViewerPath, "TJS2100\0"u8.ToArray()), "Compiled.");
    }

    [TestMethod]
    public void Inject_GivesTheSpriteViewerTheTranslatedNames()
    {
        var shown = new Dictionary<string, string> { ["私服"] = "Casual", ["笑顔"] = "Smile", ["笑顔２"] = "Smile 2", ["ジト\"目"] = "Half-\"lidded\"" };
        var translations = new Dictionary<string, string> { [ViewerPath + "#13.0"] = "Sprite Viewer" };

        string text = KiriKiriText.Decode(_format.Inject(ViewerPath, Utf16(Viewer), new PatchContent(translations, PatchContent.NoNames, null, shown), Profile)).Text;

        StringAssert.Contains(text, "function drawDressText(lay, text) { text = global.vntShownKey(text);\n");
        StringAssert.Contains(text, "function drawFaceText(lay, text) { text = global.vntShownKey(text);\n");
        Assert.IsFalse(text.Contains("drawHelp(lay, text) { text", StringComparison.Ordinal), "Not a draw…Text function.");
        Assert.IsTrue(text.EndsWith("""
            var help = %[ caption:"Sprite Viewer" ];

            // vnt: the sprite viewer draws these English names on its buttons, in place of the names the scripts pick sprites by.
            var vntShownKeys = %[
            	"ジト\"目" => "Half-\"lidded\"",
            	"ジト\"目１" => "Half-\"lidded\" 1",
            	"私服" => "Casual",
            	"私服１" => "Casual 1",
            	"笑顔" => "Smile",
            	"笑顔１" => "Smile 1",
            	"笑顔２" => "Smile 2",
            ];
            function vntShownKey(text) { var shown = global.vntShownKeys[text]; return shown !== void ? shown : text; }

            """.ReplaceLineEndings("\n"), StringComparison.Ordinal), text);
        Assert.AreEqual(1, text.Split("function drawFaceText(lay, text) { text =").Length - 1, "The function outside the viewer is left alone.");

        string crlf = KiriKiriText.Decode(_format.Inject(ViewerPath, Utf16(Viewer.ReplaceLineEndings("\r\n")), new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames, null, shown), Profile)).Text;
        StringAssert.Contains(crlf, "\r\nvar vntShownKeys = %[\r\n\t\"ジト\\\"目\" => ");

        CollectionAssert.AreEqual(Utf16(Viewer), _format.Inject(ViewerPath, Utf16(Viewer), new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames, null, new Dictionary<string, string>()), Profile),
            "No translated names: nothing changes.");
        CollectionAssert.AreEqual(Utf16(Script), _format.Inject(Path, Utf16(Script), new PatchContent(new Dictionary<string, string>(), PatchContent.NoNames, null, shown), Profile),
            "A script without the viewer takes no table.");
    }
}
