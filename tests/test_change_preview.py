#!/usr/bin/env python3
"""Read-only, complete-vector preview protocol shared by the native ports."""
import pathlib
import subprocess
import sys
import tempfile

command = [str(pathlib.Path(arg).resolve()) if pathlib.Path(arg).exists() else arg for arg in sys.argv[1:]]
with tempfile.TemporaryDirectory() as directory:
    root = pathlib.Path(directory)
    (root / "monedas.txt").write_text("euro\n4\n3\n1\n", encoding="ascii")
    (root / "stock.txt").write_text("euro\n1\n2\n-1\n", encoding="ascii")
    original = (root / "stock.txt").read_bytes()

    def preview(amount, mode="limited", lo="0", hi="unbounded"):
        return subprocess.run([*command, "--preview-change", "euro", amount, mode, lo, hi],
                              cwd=root, capture_output=True, text=True, timeout=30)

    assert preview("6").stdout.splitlines() == ["EXACT","6","4:0:1","3:2:2","1:0:0"]
    assert preview("8").stdout.splitlines() == ["NEAR","7","4:1:1","3:1:2","1:0:0"]
    assert preview("6", hi="1").stdout.splitlines() == ["NEAR","4","4:1:1","3:0:2","1:0:0"]
    assert preview("6", lo="2", hi="2").stdout.splitlines() == ["EXACT","6","4:0:1","3:2:2","1:0:0"]
    assert preview("6", mode="unlimited").stdout.splitlines()[:2] == ["EXACT","6"]
    for args in [("-1",), ("6","unknown"), ("6","limited","3","2"), ("6","limited","0","18446744073709551616")]:
        result = preview(*args)
        assert result.returncode != 0 and not result.stdout, result
    assert (root / "stock.txt").read_bytes() == original

    (root / "monedas.txt").write_text("euro\n" + "\n".join(map(str, range(10,0,-1))) + "\n", encoding="ascii")
    (root / "stock.txt").write_text("euro\n" + "1\n"*10, encoding="ascii")
    original = (root / "stock.txt").read_bytes()
    result = preview("55")
    assert result.returncode == 0, result.stderr
    lines = result.stdout.splitlines()
    assert lines[:2] == ["EXACT","55"] and len(lines) == 12, lines
    assert lines[2:] == [f"{d}:1:1" for d in range(10,0,-1)], lines
    assert (root / "stock.txt").read_bytes() == original
print("PASS: exact/nearest previews, ranges, all denominations and no inventory writes")
