from alloc_scan import scan_source


def test_alloc_scan_flags_bad_hotpath_and_passes_clean():
    bad = """
    public class Bad {
        [HotPath]
        public void Tick() {
            var list = new List<int>();
            foreach (var x in list) { }
            var c = Camera.main;
            string s = $"val={c}";
            var q = list.Where(i => i > 0);
        }
    }
    """
    findings = scan_source(bad, "Bad.cs")
    kinds = {f.kind for f in findings}
    assert "NEW_REF" in kinds
    assert "FOREACH" in kinds
    assert "CAMERA_MAIN" in kinds
    assert "STRING_INTERP" in kinds
    assert "LINQ" in kinds

    clean = """
    public class Good {
        [HotPath]
        public void Tick() {
            var v = new Vector3(1f, 2f, 3f);
            for (int i = 0; i < 4; i++) { v.x += 1f; }
        }
    }
    """
    assert scan_source(clean, "Good.cs") == []
