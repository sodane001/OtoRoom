using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using OtoRoom;

static class PluginCatalog
{
    const string PathName="plugins/Catalog.md";
    static readonly int[] Sounds=Enumerable.Range(0,Instruments.All.Length).Where(SynthTone.Supports).ToArray();
    static string Catalog()
    {
        var result=new StringBuilder();
        void Line(string text="")=>result.Append(text).Append('\n');
        Line("# .otoroomp の楽器番号とエフェクト一覧");
        Line();
        Line($"OtoRoom {UI.Version} ・ 形式 1 ｜ [開発ガイドに戻る](README.md) ｜ [PDF](../output/pdf/OtoRoom-Plugin-Guide.pdf)");
        Line();
        Line("本体の定義から作成した一覧です。名前を検索し、左端の番号またはキーを JSON に転記してください。");
        Line();
        Line($"## 楽器 `baseSound`　{Sounds.Length} 音色");
        Line();
        Line($"番号は整数です。省略すると {SynthBank.Start}（{Instruments.All[SynthBank.Start].Name}）になります。");
        Line();
        Line("| baseSound | 音色名 | 分類 |");
        Line("| ---: | --- | --- |");
        foreach(int n in Sounds){
            var item=Instruments.All[n];
            Line($"| {n} | {item.Name} | {item.Role} |");
        }
        Line();
        Line($"## エフェクト `stages[].kind`　{Effects.All.Length} 種類");
        Line();
        Line("各パラメーターは「名前　最小〜最大（初期値）単位」の順です。JSON の `a`、`b`、`from`、`to` には表示倍率を掛ける前の整数を使います。");
        Line("例として、速さの単位が「×0.1 Hz」のとき、数値 12 は画面上の 1.2 Hz です。「—」の項目は指定できません。");
        Line("各段の `mix` は 0〜100 の整数で、右端が省略時の値です。エフェクト全体の `mix` は別に指定でき、省略時は 100 です。");
        Line();
        Line("| kind | 効果名 | a | b | mix |");
        Line("| --- | --- | --- | --- | ---: |");
        string Param(Knob knob){
            if(knob==null)return "—";
            string scale=knob.Scale==1?"":"×"+knob.Scale.ToString("G",CultureInfo.InvariantCulture);
            return $"{knob.Name}　{knob.Low}〜{knob.High}（{knob.Initial}）{scale}{knob.Unit}".TrimEnd();
        }
        foreach(var fx in Effects.All.OrderBy(f=>f.Key,StringComparer.Ordinal))
            Line($"| `{fx.Key}` | {fx.Name} | {Param(fx.A)} | {Param(fx.B)} | {fx.Mix} |");
        return result.ToString();
    }
    internal static void Write()=>File.WriteAllText(PathName,Catalog(),new UTF8Encoding(false));
    internal static void Verify()
    {
        ExtendedChecks.Check(File.ReadAllText(PathName).ReplaceLineEndings("\n")==Catalog(),"plugin reference exactly matches host parameters");
        using var schema=JsonDocument.Parse(File.ReadAllText("plugins/otoroomp.schema.json"));
        var defs=schema.RootElement.GetProperty("$defs");
        var ids=defs.GetProperty("baseSound").GetProperty("enum").EnumerateArray().Select(i=>i.GetInt32());
        var keys=defs.GetProperty("kind").GetProperty("enum").EnumerateArray().Select(i=>i.GetString());
        ExtendedChecks.Check(ids.SequenceEqual(Sounds)&&keys.SequenceEqual(Effects.All.Select(f=>f.Key).Order(StringComparer.Ordinal)),"schema sound IDs and effect keys match the editor");
    }
}
