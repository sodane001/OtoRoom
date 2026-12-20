"""Rebuild the illustrated Japanese .otoroomp reference.

Run the studio18 tests first to capture the real floating window.
Requires Python 3.11+, reportlab, fontTools, Windows Noto Sans JP and BIZ UD Gothic.
"""
from __future__ import annotations

import json
import math
import os
import re
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont as OpenTypeFont
from fontTools.varLib.instancer import instantiateVariableFont
from reportlab.lib.colors import HexColor
from reportlab.lib.pagesizes import A4
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen.canvas import Canvas

base = Path(__file__).resolve().parents[1]
folder = base / "plugins"
temp = base / "tmp" / "pdfs"
temp.mkdir(parents=True, exist_ok=True)
target = base / "output" / "pdf" / "OtoRoom-Plugin-Guide.pdf"
target.parent.mkdir(parents=True, exist_ok=True)
font_path = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"
plugin_home = "https://github.com/sodane001/OtoRoom/tree/codex/otoroomp-guide/plugins"
guide = (folder / "README.md").read_text(encoding="utf-8")
catalog = (folder / "Catalog.md").read_text(encoding="utf-8")
examples = re.findall(r"```json\n([\s\S]+?)\n```", guide)
assert json.loads(examples[0]) == json.loads((folder / "FirstStep.otoroomp").read_text(encoding="utf-8"))
sounds, effects = [], []
for row in catalog.splitlines():
    if re.match(r"^\| \d+ \|", row):
        sounds.append([s.strip() for s in row.split("|")[1:-1]])
    if row.startswith("| `"):
        effects.append([s.strip(" `") for s in row.split("|")[1:-1]])
assert (len(sounds), len(effects)) == (77, 224)
w, h = A4
left, width = 40, w - 80
dark = "#102738"
ink = "#142C3B"
muted = "#465E6D"
teal = "#006C63"
mint = "#60E1C3"
blue = "#335D97"
mist = "#E9F7F3"
line = "#D4E1E6"
white = "#FFFFFF"
pale = "#F3F7FA"
code_ink = "#224477"
page = 0
used = set()


def fonts():
    # Subset the variable font before instantiating its static PDF weights.
    chars = guide + catalog + Path(__file__).read_text(encoding="utf-8")
    chars += "".join(chr(i) for i in range(32, 127))
    for name, weight in [("JP", 400), ("Bold", 700)]:
        dest = temp / f"jp-{weight}.ttf"
        font = OpenTypeFont(font_path / "NotoSansJP-VF.ttf")
        opt = subset.Options()
        opt.layout_features = []
        sub = subset.Subsetter(options=opt)
        sub.populate(text=chars)
        sub.subset(font)
        instantiateVariableFont(font, {"wght": weight}, inplace=True)
        # ReportLab deduplicates faces by PostScript name. The source variable
        # font uses the same name at every weight until its names are updated.
        style = "Bold" if name == "Bold" else "Regular"
        names = {1: "OtoRoom Guide JP", 2: style, 4: f"OtoRoom Guide JP {style}",
                 6: f"OtoRoomGuideJP-{style}"}
        for entry in font["name"].names:
            if entry.nameID in names:
                entry.string = names[entry.nameID].encode(entry.getEncoding())
        font.save(dest)
        pdfmetrics.registerFont(TTFont(name, str(dest)))
    pdfmetrics.registerFont(TTFont("Code", str(font_path / "consola.ttf")))
    pdfmetrics.registerFont(TTFont("CodeJP", str(font_path / "BIZ-UDGothicR.ttc"), subfontIndex=0))


def box(x, y, size, height, color, radius=0):
    c.setFillColor(HexColor(color))
    c.roundRect(x, h-y-height, size, height, radius, stroke=0, fill=1)


def label(x, y, value, size=10.4, font="JP", color=ink, limit=None, align="left", minimum=None):
    value = str(value)
    parts = [(font, value)]
    if font == "Code" and not value.isascii():
        parts = [("Code" if t.isascii() else "CodeJP", t)
                 for t in re.findall(r"[\x00-\x7f]+|[^\x00-\x7f]+", value)]
    measure = sum(pdfmetrics.stringWidth(t, face, size) for face, t in parts)
    if limit and measure > limit:
        scaled = size * limit / measure
        if scaled < (minimum or size * .91):
            raise ValueError(f"page {page}, y {y}, {size} -> {scaled:.2f} pt: {value}")
        size, measure = scaled, limit
    if align == "right":
        x -= measure
    elif align == "center":
        x -= measure/2
    if x < 0 or x + measure > w+.1 or y >= h-10:
        raise ValueError(f"page {page} out of bounds at {x:.0f},{y:.0f}: {value}")
    c.setFillColor(HexColor(color))
    text = c.beginText(x, h-y)
    for face, t in parts:
        glyphs = pdfmetrics.getFont(face).face.charToGlyph
        missing = {ch for ch in t if ord(ch) not in glyphs and not ch.isspace()}
        if missing:
            raise ValueError(f"Unsupported glyphs for {face} in {value} {missing}")
        text.setFont(face, size)
        text.textOut(t)
        used.add(face)
    c.drawText(text)
    return measure


def rule(y, x=left, length=width, color=line, height=.65):
    box(x, y, length, height, color)


def jump(dest, x, y, size, height):
    rect = (x, h-y-height, x+size, h-y)
    if isinstance(dest, int):
        c.linkAbsolute("", f"p{dest}", rect, thickness=0)
    else:
        c.linkURL(dest, rect, relative=0, thickness=0)


def start(title, section, subtitle=None, cover=False, number=None):
    global page
    if page:
        c.showPage()
    page += 1
    if number:
        assert page == number
    c.bookmarkPage(f"p{page}")
    c.addOutlineEntry(f"{page:02d}  {title}", f"p{page}", level=0)
    if cover:
        return
    box(0, 0, w, h, white)
    box(left, 30, 5, 12, teal, 1)
    label(left+12, 40, "OtoRoom", 10.8, "Bold", dark)
    label(left+76, 40, "専用プラグイン開発ガイド", 9.1, "JP", muted)
    label(w-left, 40, section, 9.1, "Bold", teal, align="right")
    rule(54)
    label(left, 91, title, 22.5, "Bold", dark, width)
    if subtitle:
        label(left, 114, subtitle, 10, "JP", muted, width)
    rule(789)
    label(left, 810, "OtoRoom  0.0.18      /      .otoroomp   v1", 8.7, "Bold", muted)
    label(w-left-57, 810, "目次に戻る", 8.7, "Bold", teal, align="right")
    jump(1, w-left-108, 793, 57, 24)
    label(w-left, 811, f"{page:02d}", 12.5, "Bold", dark, align="right")


def sub(y, text, number=""):
    x = left
    if number:
        label(x, y, number, 11.8, "Bold", teal)
        x += 26
    label(x, y, text, 13.1, "Bold", dark, width-26)


def body(y, *lines, x=left, length=width, size=10.5, lead=18, color=ink):
    for s in lines:
        label(x, y, s, size, "JP", color, length)
        y += lead
    return y


def callout(y, title, *lines):
    height = 42 + len(lines)*17
    box(left, y, width, height, mist, 5)
    box(left, y+10, 3, height-20, teal)
    label(left+14, y+22, title, 11, "Bold", teal, width-28)
    body(y+42, *lines, x=left+14, length=width-28, size=10, lead=17)


def code(y, snippet, title, size=10.5, leading=14, x=left, length=width):
    lines = snippet.splitlines()
    height = 43 + len(lines)*leading
    box(x, y, length, height, pale, 5)
    box(x, y, length, 24, "#DCE8EF", 5)
    box(x, y+19, length, 5, "#DCE8EF")
    label(x+13, y+16, title, 9.1, "Bold", muted, length-26)
    for i, text in enumerate(lines):
        label(x+13, y+40+i*leading, text, size, "Code", code_ink, length-26)
    return y+height


def table(y, headers, rows, widths, row_height=25, font_size=9.7, x=left, first="Code", padding=8, minimum=None):
    length = sum(widths)
    assert x+length <= w-left+.1
    box(x, y, length, 23, dark, 3)
    box(x, y+18, length, 5, dark)
    at = x
    for field, space in zip(headers, widths, strict=True):
        label(at+padding, y+15.5, field, 9.2, "Bold", white, space-2*padding)
        at += space
    y += 23
    for idx, fields in enumerate(rows):
        if idx%2 == 0:
            box(x, y, length, row_height, pale)
        at = x
        for col, (field, space) in enumerate(zip(fields, widths, strict=True)):
            face = first if col == 0 else "JP"
            color = teal if col == 0 else ink
            label(at+padding, y+row_height*.5+font_size*.34, field, font_size, face, color,
                  space-2*padding, minimum=minimum)
            at += space
        y += row_height
    rule(y, x, length)
    return y


def waveform(x, y, length, height, values, color=teal, repeats=3, stroke=1.5):
    def shape(t):
        return sum(a * math.sin(2 * math.pi * repeats*t*(i+1)) for i, a in enumerate(values))
    n = 1100
    samples = [shape(i/n) for i in range(n+1)]
    scale = .48*height/max(abs(f) for f in samples)
    p = c.beginPath()
    p.moveTo(x, h-y)
    for i, value in enumerate(samples):
        p.lineTo(x+length*i/n, h-y+value*scale)
    c.setStrokeColor(HexColor(color))
    c.setLineWidth(stroke)
    c.drawPath(p, stroke=1, fill=0)


def cover():
    start("専用プラグイン開発ガイド", "", cover=True, number=1)
    box(0, 0, w, h, dark)
    c.drawImage(str(base / "assets" / "OtoRoom.png"), left, h-76, 34, 34, mask="auto")
    label(left+46, 67, "OtoRoom", 19, "Bold", white)
    label(w-left, 64, "0.0.18    /    FORMAT  1", 10, "Bold", mint, align="right")
    rule(96, color="#305464")
    label(left, 149, ".otoroomp", 36, "Bold", mint)
    label(left, 201, "専用プラグイン開発ガイド", 33, "Bold", white, width)
    body(239, "はじめの一歩は、再生と停止ができる小さなウィンドウ。", "そこに自作の楽器とエフェクトを加えて、演奏パネルを組み立てます。",
         size=12.5, lead=22, color="#D9E6EB")
    rule(291, color="#305464")
    label(left, 329, "目次", 15, "Bold", white)
    label(left+46, 328, "項目を押すと移動します", 9.6, "JP", "#B6D1D7")
    items = [(2, "動く作例から始める"), (3, "ファイル形式と識別子"), (4, "ウィンドウと操作部品"),
             (5, "倍音から楽器を作る"), (6, "音作りの設定表"), (7, "エフェクトをつなぐ"),
             (8, "ノブと処理段の対応"), (9, "検査・更新・配布"), (10, "楽器番号一覧　77 音色"),
             (11, "エフェクト一覧　224 種類")]
    for i, (dest, title) in enumerate(items):
        y = 366+i*32
        label(left, y, f"{dest:02d}", 10.3, "Bold", mint)
        label(left+35, y, title, 11.5, "JP", white, 223)
        rule(y+11, length=252, color="#294752")
        jump(dest, left, y-16, 251, 28)
    image_file = base/"checks"/"Studio018"/"Floating.png"
    iw, ih = 220, 220*638/453
    ix, iy = w-left-iw, 323
    box(ix-6, iy-6, iw+12, ih+12, "#365460", 6)
    c.drawImage(str(image_file), ix, h-iy-ih, width=iw, height=ih, preserveAspectRatio=True)
    label(ix+iw/2, 666, "作例   Glass Garden   /   硝子の演奏室", 9.2, "JP", "#B6D1D7", iw, "center")
    waveform(left, 732, width, 49, [100, 14, 38, 4, 7, 0, 18, 1, 0, 0, 4], mint, 5, 1.35)
    rule(779, color="#305464")
    label(left, 806, "Windows 10 / 11   x64", 9.5, "Bold", "#B6D1D7")
    label(w-left, 806, "GitHub  で作例と仕様を開く  →", 10, "Bold", mint, align="right")
    jump(plugin_home, w-left-184, 787, 185, 32)


def quick_start():
    start("ミニプレイヤーを作る", "01    /    はじめの一歩",
          "テキストエディターと OtoRoom 0.0.18 があれば、再生や停止を操作するパネルを作れます。", number=2)
    sub(153, "ファイルを保存する", "01")
    body(177, "下の JSON をコピーして、UTF-8 で FirstStep.otoroomp として保存します。",
         "メモ帳ではファイルの種類を「すべてのファイル」にし、末尾の .txt を外します。")
    stop = code(214, examples[0], "FirstStep.otoroomp     /     この枠の中がファイルの全内容です", 10.6, 13.2)
    assert stop < 505
    sub(535, "登録して再生する", "02")
    body(559, "セットアップ後にファイルをダブルクリックし、名前と ID を確認して登録します。",
         "アプリ内では F4 で「専用プラグイン」を開き、「読み込む…」から選べます。",
         "曲を開いたら「ミニプレイヤー」の「表示」を押します。音符を置いた曲で、再生中に",
         "位置と左右メーターが動くことを確認し、再生・一時停止と停止を試します。")
    sub(655, "自分のプラグインに変える", "03")
    body(679, "最初に id を自分の識別子へ変更します。name は画面で見分けやすい名前にしましょう。",
         "同じ id で登録し直すと、確認後にそのプラグインが更新されます。")
    callout(720, "次の作例を試す", "同梱の GlassGarden.otoroomp には、楽器 2 個、効果 1 個、演奏用の画面 1 個が入っています。")


def package():
    start("ファイル形式と識別子", "02    /    基本仕様",
          "1 個の JSON ファイルに本体の部品を組み合わせて記述します。スクリプトや DLL は実行できません。", number=3)
    sub(151, "ルートの項目")
    table(165, ["キー", "指定", "内容"], [
        ["formatVersion", "必須", "ファイル形式。整数の 1 を指定"],
        ["id", "必須", "パッケージ固有の ID。更新時も同じ値を使用"],
        ["name", "必須", "表示名。48 文字以内"],
        ["version", "必須", '"1.0.0" のような文字列。各部分は数字 1〜4 桁'],
        ["author", "任意", "作者名。64 文字以内"],
        ["description", "任意", "パッケージの説明。240 文字以内"],
        ["windows", "任意", "ウィンドウの配列。最大 8 件"],
        ["instruments", "任意", "楽器の配列。最大 32 件"],
        ["effects", "任意", "エフェクトの配列。最大 32 件"],
    ], [113, 55, width-168], 23.2, 10.1)
    sub(432, "3 種類の項目に共通の情報")
    body(456, "配列全体で 1 件以上の項目が必要です。項目ごとに id と name（40 文字以内）を指定します。",
         "任意の tags は 100 文字以内の検索用文字列、description は 180 文字以内の説明です。",
         "楽器、エフェクト、ウィンドウで同じ項目 ID を共有することはできません。")
    sub(535, "ファイルの読み取り規則")
    body(559, "UTF-8 で 256 KiB（262,144 バイト）以内にします。BOM は任意、入れ子は 16 階層までです。",
         "大文字と小文字を区別します。数値は整数です。コメント、末尾のカンマ、未知のキー、",
         "キーの重複、null は使えません。指定しない項目はキーごと省略します。",
         "表示文字列の長さは UTF-16 のコード単位で数えます。改行、制御文字、空白だけの文字列、",
         "双方向表示の制御文字（U+202A〜202E、U+2066〜2069）は使えません。")
    callout(670, "ID の例    myname.night-keys",
            "1〜48 文字で半角英小文字から始め、英小文字か数字で終えます。途中では「-」「.」も使えます。",
            "ピリオドの連続は使えません。表示名を変えても id を保つと楽器や効果への参照が維持されます。")


def windows():
    start("ウィンドウと操作部品", "03    /    windows",
          "各ウィンドウに controls 配列を用意します。部品は記述順に上から 1〜32 個並びます。", number=4)
    table(141, ["type", "target", "動作・表示内容"], [
        ["heading", "省略", "見出し。label は必須で最大 48 文字"],
        ["text", "省略", "説明文。label は必須で最大 240 文字"],
        ["status", "省略", "位置・テンポ・編集対象を表示。label は省略"],
        ["meter", "省略", "マスター出力の左右レベル。label は省略"],
        ["preview", "楽器 ID", "試聴。もう一度押すと停止"],
        ["instrument", "楽器 ID", "編集中の楽器アイテムに音色を適用"],
        ["newInstrument", "楽器 ID", "再生位置付近に楽器アイテムを追加"],
        ["effect", "効果 ID", "選択対象に 1 個追加。押すたびに増える"],
        ["command", "playPause / stop", "再生・一時停止 / 先頭に戻って停止"],
        ["tool", "下表のツール ID", "本体のウィンドウを開く"],
    ], [105, 113, width-218], 23.8, 9.8)
    body(429, "ボタンの label は 48 文字以内です。省略すると本体が操作名や対象名を表示します。",
         "楽器と効果には同じファイル内の ID を指定します。歌声・外部音源・クリップの選択中に",
         "instrument を押すと、選択中の素材を保ったまま別の楽器アイテムを作ります。", size=10.1)
    sub(510, "tool で開ける 14 の画面")
    rows = [
        ["roll", "ピアノロール", "arrange", "タイムライン"],
        ["mix", "ミキサー", "sounds", "音源"],
        ["fx", "エフェクト", "fxpanel", "エフェクトパネル"],
        ["track", "プロパティ", "synth", "シンセサイザー"],
        ["utau", "UTAU エディター", "tune", "手動調声"],
        ["master", "マスタリング", "beat", "ビート"],
        ["tempo", "テンポマップ", "score", "五線譜"],
    ]
    span = (width-12)/2
    for i in range(2):
        table(525, ["ID", "表示先"], [r[i*2:i*2+2] for r in rows], [77, span-77], 21.4, 9.7, left+i*(span+12))
    code(716, '{ "type": "preview", "target": "bell", "label": "硝子の鍵盤を聴く" }',
         "controls に入れるボタンの例　／　次ページの楽器を参照", 10.2)


def instrument():
    start("倍音から楽器を作る", "04    /    instruments",
          "instruments 配列の中に 1 項目ずつ楽器を定義します。試聴するときは F3 から「プラグイン」を選びます。", number=5)
    y = code(138, examples[1], "instruments の 1 項目     /     硝子の鍵盤", 10.7, 14.2)
    assert y < 360
    body(350, "2 ページの windows と同じ階層に instruments 配列を追加し、この項目を入れます。", size=9.7, color=muted)
    sub(392, "音の形を決める")
    body(416, "baseSound で土台となる内蔵シンセを選びます。省略時は 200（モーフリード）です。",
         "tone は必須です。空のオブジェクト {} なら、土台の音をそのまま使えます。",
         "harmonics は基音、2 倍音、3 倍音の順に 1〜32 個の整数を並べます。先頭は 1〜100、",
         "続く値は −100〜100 です。負の値は位相を反転させます。")
    sub(518, "基音を残して高い成分を足す")
    partials = json.loads(examples[1])["tone"]["harmonics"]
    for i, (name, values, color) in enumerate([
            ("基音だけ   [100]", [100], blue),
            ("硝子の鍵盤   /   11 成分の指定", partials, teal)]):
        span = (width-14)/2
        x = left+i*(span+14)
        box(x, 534, span, 100, pale, 4)
        label(x+12, 555, name, 9.7, "Bold", color)
        rule(593, x+12, span-24, "#BCD0DB")
        waveform(x+12, 593, span-24, 54, values, color, repeats=2)
    body(652, "図は相対振幅をそろえた合成波形です。フィルターや音量の変化を加える前の形を示しています。",
         size=9.1, color=muted)
    callout(681, "blend を忘れずに",
            "倍音を使うときは blend を 1〜100 にします。100 では追加波形だけが鳴ります。",
            "小さくすると土台の音も混ざります。harmonics の指定は wave の番号より優先されます。")


def tone():
    start("音作りの設定表", "05    /    tone",
          "各値は整数で指定します。音の立ち上がりや余韻を省略すると、土台のシンセの値を引き継ぎます。", number=6)
    table(139, ["キー", "範囲", "省略時", "意味"], [
        ["wave", "0〜19", "3", "追加波形。番号は下表を参照"],
        ["blend", "0〜100", "0", "追加波形の割合（%）"],
        ["spread", "0〜48", "8", "広がり（cent）"],
        ["octave", "−2〜2", "0", "オクターブ"],
        ["fine", "−100〜100", "0", "微調整（cent）"],
        ["filter", "0〜4", "0", "フィルターの種類"],
        ["cutoff", "30〜19000", "3800", "周波数（Hz）"],
        ["resonance", "0〜100", "12", "共鳴（%）"],
        ["rate", "1〜180", "8", "揺れの速さ。値 × 0.1 Hz"],
        ["depth", "0〜100", "0", "揺れの深さ（%）"],
        ["drive", "0〜100", "0", "歪み（%）"],
        ["volume", "−24〜12", "0", "音量（dB）"],
        ["attack", "1〜4000", "土台", "立ち上がり（ms）"],
        ["decay", "1〜6000", "土台", "減衰（ms）"],
        ["sustain", "0〜100", "土台", "保持（%）"],
        ["release", "5〜4000", "土台", "余韻（ms）"]
    ], [98, 96, 73, width-267], 20.2, 9.7)
    sub(521, "フィルター番号    /    filter")
    body(544, "0  オフ　　 1  ローパス　　 2  ハイパス　　 3  バンドパス　　 4  ノッチ")
    sub(582, "追加波形の番号    /    wave")
    waves = ["サイン波", "ソフト", "リード", "ノコギリ波", "中空波", "パルス", "細いパルス", "オルガン", "ワイヤー",
             "チャイム", "プリズム", "エア", "8bit 三角波", "ウェーブフォールド", "位相歪み", "レゾナンス",
             "コーム", "グロウル", "母音", "スパーク"]
    span = (width-24)/4
    for i in range(4):
        table(599, ["No.", "波形"], [[k,waves[k]] for k in range(i*5, i*5+5)], [29, span-29], 22.2, 9.35,
              left+i*(span+8), padding=5, minimum=8.5)
    body(761, "倍音を指定せずに波形を試すには、blend を 50 にして wave を変えます。", size=9.6, color=teal)


def effect():
    start("エフェクトをつなぐ", "06    /    effects",
          "最大 6 段の内蔵処理を組み合わせ、F5 の一覧に 1 個のエフェクトとして追加できます。", number=7)
    y = code(139, examples[2], "effects の 1 項目     /     朝露エコーを 1 個のノブで操作する例", 10.4, 13.2)
    assert y < 478
    body(452, "この項目を effects 配列に入れます。F5 で「朝露エコー」を検索し、音のあるアイテムに追加します。", size=9.7, color=muted)
    sub(490, "stages に書いた順番で音が流れる")
    span = (width-3*21)/4
    for i, (key, detail) in enumerate([
            ("入力", "原音"), ("0     chorus", "コーラス"), ("1     delay", "ディレイ"), ("出力", "全体の mix")]):
        at = left+i*(span+21)
        box(at, 509, span, 54, mist if i in (1, 2) else pale, 4)
        label(at+span/2, 530, key, 10.8, "Bold", teal if i in (1, 2) else ink, align="center")
        label(at+span/2, 549, detail, 9.4, "JP", muted, align="center")
        if i != 3:
            label(at+span+10.5, 540, "→", 12, "Bold", muted, align="center")
    body(592, "各段には kind を指定します。a、b、mix の省略時は巻末の効果別の初期値を使います。",
         "1 段目のコーラスは速さ 0.6 Hz、深さ 38 % です。2 段目のディレイは、処理した音を",
         "46 % 混ぜます。「距離」を動かすと、間隔と反復が同時に変わります。")
    callout(667, "各段の mix と全体の mix",
            "各段の mix はその段の適用量です。全体の mix は最後に処理結果と原音を混ぜる割合です。",
            "両方とも 0〜100。全体の mix を省略すると 100、0 にすると原音を聴けます。")


def knobs():
    start("ノブと処理段の対応", "07    /    knobs  &  links",
          "1 個のノブに複数の操作をまとめられます。調整には Shift + F5 のエフェクトパネルを使います。", number=8)
    table(140, ["オブジェクト", "キー", "必須の内容"], [
        ["effect", "stages", "内蔵エフェクト 1〜6 段。各段の kind は巻末から選択"],
        ["effect", "knobs", "ノブ 1〜2 個。記述順に A、B に対応"],
        ["knob", "name", "ノブの表示名。16 文字以内"],
        ["knob", "initial", "初期位置。整数の 0〜100"],
        ["knob", "links", "1 個のノブにつき接続先を 1〜18 件指定"],
        ["link", "stage", "対象の段番号。先頭が 0、次が 1"],
        ["link", "param", "操作する項目。a、b、mix のいずれか"],
        ["link", "from / to", "ノブが 0 % のときの値 / 100 % のときの値"]
    ], [97, 88, width-185], 24.4, 9.7)
    sub(397, "「距離」の実際の動き")
    body(422, "前ページの例では、段番号 1 のディレイに 2 本のリンクを接続しています。ノブ位置を p % と",
         "すると、各値は from + (to − from) × p / 100 で直線的に変化します。")
    table(460, ["距離", "0 %", "50 %", "100 %"], [
        ["間隔   /   a", "90 ms", "330 ms", "570 ms"],
        ["反復   /   b", "17 %", "44.5 %", "72 %"],
    ], [134, 127, 127, width-388], 25, 10, first="Bold")
    sub(568, "接続のチェック")
    body(592, "同じ段の同じ値には、ノブ全体で 1 回だけ接続できます。接続した値は固定値に優先します。",
         "from と to は範囲内の異なる整数です。from を大きくすると逆方向に動きます。",
         "b がないエフェクトでは b を指定できません。外部 VST や他の .otoroomp は段に使えません。")
    callout(664, "2 個目のノブを加える",
            "同梱版の Glass Garden は「揺れ」も備えています。接続先は stage 0 の mix で、範囲は 0〜68。",
            "「距離」で反射を変えながら、コーラスの量を別のノブで調整できます。")


def distribution():
    start("検査・更新・配布", "08    /    動作確認",
          "配布前にファイルの検査と、実際の曲を使った再生テストを行います。", number=9)
    sub(149, "登録せずに検査する", "01")
    body(172, "OtoRoom.exe があるフォルダーで PowerShell を開き、検査したいファイルを指定します。")
    code(190, r'''$file = (Resolve-Path '.\plugins\GlassGarden.otoroomp').Path
$argsList = "--check-plugin `"$file`""
$check = Start-Process '.\OtoRoom.exe' -ArgumentList $argsList -Wait -PassThru
$check.ExitCode''', "PowerShell    /    終了コード 0 は成功、1 は失敗", 10.2)
    body(316, "エラーの原因は画面の「読み込む…」からも確認できます。.NET 10 のある開発環境では",
         'dotnet .\\OtoRoom.dll --check-plugin "$file" で結果をコンソールに表示できます。')
    sub(375, "登録したコピーを管理する", "02")
    body(399, r"通常の保存先は %LOCALAPPDATA%\OtoRoom\Plugins で、無効を含め最大 64 件です。",
         "原本を変更したら「読み込む…」で同じ ID を選び、更新を確認します。版の大小にかかわらず",
         "確認後に置き換わり、無効状態は維持されます。「再読み込み」は登録済みのコピーを読み直します。",
         "削除しても原本と曲に保存した楽器・効果の設定は残ります。画面を使うには再登録が必要です。")
    sub(497, "配布前の確認", "03")
    body(521, "新規の曲で試聴、適用、保存、再読み込みを行い、登録を無効にしても同じ音で鳴るか確かめます。",
         "作者の ID、版、対応する本体のバージョン、使い方、利用条件を添えて配布します。")
    table(567, ["症状", "確認すること"], [
        ["開けない", "末尾の .txt を外し、「プログラムから開く」で OtoRoom を指定"],
        ["一覧に出ない", "登録を有効にして、F3 または F5 の「プラグイン」を選択"],
        ["参照先のエラー", "target の ID、段番号、型、ノブの重複、数値の範囲を確認"],
    ], [116, width-116], 23.5, 9.7, first="Bold")
    box(left, 686, width, 81, mist, 5)
    label(left+13, 707, "GitHub で作例と JSON Schema を開く   →", 10.9, "Bold", teal)
    label(left+13, 728, plugin_home, 9.6, "Code", code_ink, width-26)
    label(left+13, 750, "Schema はエディターで関連付けます。プラグインの中に $schema は書きません。", 9.7, "JP", ink)
    jump(plugin_home, left, 686, width, 81)


def sound_reference():
    start("楽器番号一覧", "付録  A    /    baseSound",
          "全 77 音色。baseSound に左端の整数を指定します。省略時は 200（モーフリード）です。", number=10)
    span = (width-12)/2
    for i in range(2):
        table(137, ["番号", "音色名", "分類"], sounds[i*39:(i+1)*39],
              [37, 128, span-165], 15.55, 8.45, left+i*(span+12), first="Bold", padding=4.5, minimum=7.4)


def effect_reference():
    for i in range(8):
        group = effects[i*28:(i+1)*28]
        start("エフェクト一覧", f"付録  B    /    {i+1}   of   8",
              f"全 224 種類     /     {group[0][0]}   –   {group[-1][0]}      •      kind のアルファベット順", number=11+i)
        table(137, ["kind", "効果名", "a", "b", "mix"], group,
              [79, 101, 153, width-361, 28], 20.1, 8.4, padding=4.0, minimum=7.15)
        body(747, "各欄は「名前　最小〜最大（初期値）単位」です。×0.1 Hz などの倍率を掛ける前の整数を指定します。",
             "— の項目は指定できません。右端は各段の mix の初期値です。指定範囲は全段共通で 0〜100 です。",
             size=9.1, lead=15, color=muted)


if __name__ == "__main__":
    fonts()
    c = Canvas(str(target), pagesize=A4, pageCompression=1, invariant=1)
    c.setTitle("OtoRoom 専用プラグイン開発ガイド  |  .otoroomp v1")
    c.setAuthor("OtoRoom")
    c.setSubject("OtoRoom 0.0.18  /  ファイル仕様・作例・楽器番号とエフェクトの一覧")
    for draw in (cover, quick_start, package, windows, instrument, tone, effect, knobs, distribution, sound_reference, effect_reference):
        draw()
    assert page == 18 and used == {"JP", "Bold", "Code", "CodeJP"}
    c.save()
    print(f"OK   {page} pages   {len(sounds)} instruments   {len(effects)} effects   {target.name}")
