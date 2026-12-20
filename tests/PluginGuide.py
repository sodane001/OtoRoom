"""Optional developer check for the embedded examples, schema and PDF navigation."""
import json
import re
from pathlib import Path

import jsonschema
import pymupdf
from pypdf import PdfReader

root = Path(__file__).resolve().parents[1]
folder = root / "plugins"
path = root / "output" / "pdf" / "OtoRoom-Plugin-Guide.pdf"
schema = json.loads((folder / "otoroomp.schema.json").read_text(encoding="utf-8"))
validator = jsonschema.Draft202012Validator(schema)
validator.check_schema(schema)
for sample in folder.glob("*.otoroomp"):
    validator.validate(json.loads(sample.read_text(encoding="utf-8")))

guide = (folder / "README.md").read_text(encoding="utf-8")
examples = [json.loads(x) for x in re.findall(r"```json\n([\s\S]+?)\n```", guide)]
assert len(examples) == 3
doc = pymupdf.open(path)
p = PdfReader(path)
assert len(doc) == len(p.pages) == len(p.outline) == 18
assert [item.get("page") for item in doc[0].get_links() if "page" in item] == list(range(1, 11))
assert all(any(l.get("page") == 0 for l in pg.get_links()) for pg in list(doc)[1:])
urls = [l["uri"] for pg in doc for l in pg.get_links() if "uri" in l]
assert len(urls) == 2 and len(set(urls)) == 1 and urls[0].startswith("https://github.com/sodane001/OtoRoom/")
for i, expected in zip((1, 4, 6), examples, strict=True):
    for text in (doc[i].get_text(), p.pages[i].extract_text()):
        obj, _ = json.JSONDecoder().raw_decode(text[text.index("{"):])
        assert obj == expected, (i, obj)

package = {**examples[0], "instruments": [examples[1]], "effects": [examples[2]]}
validator.validate(package)
output = root / "checks" / "Studio018"
output.mkdir(parents=True, exist_ok=True)
(output / "PDF Example.otoroomp").write_text(json.dumps(package, ensure_ascii=False), encoding="utf-8")
for value in ({"formatVersion": 2}, {"id": "x..y"}, {"exec": "cmd"}, {"windows": []},
              {"instruments": [{"id": "bell", "name": "bell", "tone": {"harmonics": [-10]}}]}):
    assert not validator.is_valid({**examples[0], **value})
for stage in ({"kind": "gain", "b": 2}, {"kind": "delay", "a": 1001}, {"kind": "vst"}):
    assert not validator.is_valid({**package, "effects": [{**examples[2], "stages": [stage]}]})

keys = [key for pg in list(doc)[10:] for key in pg.get_text().splitlines()
        if key in schema["$defs"]["kind"]["enum"]]
assert keys == schema["$defs"]["kind"]["enum"]
assert [int(n) for n in re.findall(r"^\d{1,3}$", doc[9].get_text(), re.M)[1:]] == schema["$defs"]["baseSound"]["enum"]
print("OK   18 pages, links, 77 synths, 224 effects, JSON examples extracted from PDF by both readers, schema")
