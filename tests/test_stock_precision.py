#!/usr/bin/env python3
"""Exercise long decimal records without modifying the repository inventory."""
import json
import subprocess
import sys
import tempfile
from pathlib import Path


def run(command, directory):
    result = subprocess.run(command, cwd=directory, capture_output=True, text=True, timeout=30)
    assert result.returncode == 0, (result.stdout, result.stderr)


def main():
    args = sys.argv[1:]
    helper = None
    if "--native-helper" in args:
        index = args.index("--native-helper")
        helper = str(Path(args[index + 1]).resolve())
        args = args[:index]
    command = [str(Path(part).resolve()) if Path(part).exists() else part for part in args]
    assert command
    with tempfile.TemporaryDirectory(prefix="stock-precision-") as directory:
        root = Path(directory)
        denominations = root / "monedas.txt"
        inventory = root / "stock.txt"
        output = root / "output.json"
        for digits in (254, 255, 256, 1024, 4096):
            large = "1" + "9" * (digits - 1)
            denominations.write_text(f"euro\n{large}\n1\nother\n2\n", encoding="ascii")
            original = f"euro\n{large}\n7\nother\n3\n"
            inventory.write_text(original, encoding="ascii")
            run([*command, "--export-stock-json", str(output)], root)
            entries = {entry["nombre"]: entry for entry in json.loads(
                output.read_text(encoding="utf-8"))["monedas"]}
            assert set(entries) == {"euro", "other"}, digits
            assert list(map(str, entries["euro"]["denominaciones"])) == [large, "1"], digits
            assert list(map(str, entries["euro"]["stock"])) == [large, "7"], digits
            assert list(map(str, entries["other"]["stock"])) == ["3"], digits
            assert inventory.read_text(encoding="ascii") == original
            if helper:
                run([helper, "increment", large], root)
                assert inventory.read_text(encoding="ascii") == original.replace("\n7\n", "\n8\n")
        if helper:
            denominations.write_text("euro\n5\n1\nother\n2\n", encoding="ascii")
            for malformed in ("euro\n7\nother\n3\n", "euro\n7\n8\n9\nother\n3\n"):
                inventory.write_text(malformed, encoding="ascii")
                original = inventory.read_bytes()
                run([helper, "reject-write", "1"], root)
                assert inventory.read_bytes() == original
            inventory.write_text("euro\n" + "9" * 4097 + "\n7\nother\n3\n", encoding="ascii")
            run([helper, "reject-load", "1"], root)
            original = inventory.read_bytes()
            run([helper, "reject-write", "1"], root)
            assert inventory.read_bytes() == original
            inventory.write_text("euro\n7\n8\nother\n3\n", encoding="ascii")
            original = inventory.read_bytes()
            run([helper, "reject-write", "9" * 4097], root)
            assert inventory.read_bytes() == original
    print("Stock precision verified: 254, 255, 256, 1024 and 4096 decimal digits")


if __name__ == "__main__":
    main()
