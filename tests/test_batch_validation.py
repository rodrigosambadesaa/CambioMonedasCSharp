#!/usr/bin/env python3
"""Cross-language CSV contract: modes, exact/ranged coin limits and rejection paths."""
import csv
import io
from pathlib import Path
import subprocess
import sys
import tempfile

CASES = [
    ("a", "6", "=2", "OK total=2"),
    ("A", "6", "=2", "OK total=2"),
    ("b", "6", "=2", "OK total=2"),
    ("c", "6", "=2", "OK total=2"),
    ("", "6", "=2", "OK total=2"),
    ("a", "6", "2-2", "OK total=2"),
    ("a", "6", "0-2", "OK total=2"),
    ("a", "6", "2", "OK total=2"),
    ("a", "6", "=1", "NO"),
    ("a", "6", "0", "NO"),
    ("a", "6", "=0", "NO"),
    ("a", "6", "2garbage", "ERROR"),
    ("a", "6", "+2", "ERROR"),
    ("a", "6", "-1", "ERROR"),
    ("a", "6", "1-", "ERROR"),
    ("a", "6", "1-0", "ERROR"),
    ("a", "6", "1-2-3", "ERROR"),
    ("a", "6", "=2-3", "ERROR"),
    ("a", "6", "=", "ERROR"),
    ("a", "6", "9999999999999999999999999999999", "ERROR"),
    ("x", "6", "2", "ERROR"),
    ("ac", "6", "2", "ERROR"),
    ("a", "x", "=2", "ERROR"),
]
def main():
    if len(sys.argv) < 2:
        raise SystemExit("usage: test_batch_validation.py EXECUTABLE [ARG ...]")
    command = [str(Path(part).resolve()) if Path(part).exists() else part
               for part in sys.argv[1:]] + ["--stream"]
    with tempfile.TemporaryDirectory(prefix="progvoraz-batch-validation-") as tmp:
        root = Path(tmp)
        (root / "monedas.txt").write_text("euro\n4\n3\n1\ndolar\n5\n1\n", encoding="utf-8")
        (root / "stock.txt").write_text("euro\n5\n5\n5\ndolar\n6\n6\n", encoding="utf-8")
        rows = [("mode", "currency", "amount", "range")]
        rows += [(mode, "euro", amount, limit) for mode, amount, limit, _ in CASES]
        buf = io.StringIO()
        csv.writer(buf, lineterminator="\n").writerows(rows)
        result = subprocess.run(command, input=buf.getvalue(), cwd=root,
                                capture_output=True, text=True, timeout=90)
        assert result.returncode == 0, (result.returncode, result.stdout, result.stderr)
        table = list(csv.reader(io.StringIO(result.stdout)))
        assert len(table) == len(CASES) + 1, (len(table), len(CASES), result.stdout)
        assert len(table[0]) == 5, table[0]
        for i, (mode, amount, limit, expected) in enumerate(CASES, 1):
            row = table[i]
            assert len(row) == 5, (i, row)
            assert row[3] == expected or (expected == "ERROR" and row[3] == "ERROR"), (
                f"case {i}: mode={mode!r}, amount={amount!r}, range={limit!r}, "
                f"expected {expected!r}, actual {row!r}"
            )
        assert (root / "stock.txt").read_text(encoding="utf-8") == (
            "euro\n5\n5\n5\ndolar\n6\n6\n"
        ), "CSV calculations unexpectedly mutated inventory"
        invalid = subprocess.run(command, input="a,euro,6,2,ignored\na,euro,6\0,2\na,euro,\na,euro,6,2\n",
                                 cwd=root, capture_output=True, text=True, timeout=30)
        assert invalid.returncode == 0, invalid.stderr
        malformed = list(csv.reader(io.StringIO(invalid.stdout)))
        assert [row[3] for row in malformed[1:]] == ["ERROR", "ERROR", "ERROR", "OK total=2"], malformed
        # A bare CR inside a record must never become a second operation.
        # Send raw bytes so Python's platform newline conversion cannot
        # change the exact wire input under test.
        framing = subprocess.run(command,
                                 input=b"a,euro,6,2\ra,euro,6,2\na,euro,6,2\r\na,euro,6,2",
                                 cwd=root, capture_output=True, timeout=30)
        assert framing.returncode == 0, framing.stderr
        framed_rows = list(csv.reader(io.StringIO(framing.stdout.decode("utf-8"))))
        assert [row[3] for row in framed_rows[1:]] == ["ERROR", "OK total=2", "OK total=2"], framed_rows
        # Ctrl-Z is an invalid byte, never an implicit end of file.
        raw = b"a,euro,6,2\x1a\na,euro,6,2\r\r\na,euro,6,2\r\n"
        raw_file = root / "raw.csv"
        raw_file.write_bytes(raw)
        for args, payload in ((command, raw),
                              (command[:-1] + ["--input", str(raw_file)], None)):
            framed = subprocess.run(args, input=payload, cwd=root,
                                    capture_output=True, timeout=30)
            assert framed.returncode == 0, framed.stderr
            records = list(csv.reader(io.StringIO(framed.stdout.decode("utf-8"))))
            assert [row[3] for row in records[1:]] == ["ERROR", "ERROR", "OK total=2"], records
        (root / "monedas.txt").write_text("euro\n1\n", encoding="utf-8")
        (root / "stock.txt").write_text("euro\n1\n", encoding="utf-8")
        huge = "9" * 300
        large = subprocess.run(command, input=f"a,euro,{huge},\n", cwd=root,
                               capture_output=True, text=True, timeout=30)
        assert large.returncode == 0, large.stderr
        row = list(csv.reader(io.StringIO(large.stdout)))[1]
        assert row[3] == "OK total=" + huge and row[4] == "1:" + huge + ";", row
        # A log destination that is a directory must not publish the CSV.
        previous = root / "previous.csv"
        previous.write_bytes(b"existing export\n")
        (root / "source.csv").write_text("a,euro,1\n", encoding="utf-8")
        (root / "log-directory").mkdir()
        failed = subprocess.run(command[:-1] + ["--input", "source.csv", "--output",
                                "previous.csv", "--log", "log-directory"],
                                cwd=root, capture_output=True, timeout=30)
        assert failed.returncode != 0, failed.stdout
        assert previous.read_bytes() == b"existing export\n"
        assert not list(root.glob(".progvoraz-batch-*")), "CSV staging leaked"
        assert not list(root.glob(".progvoraz-log-*")), "log staging leaked"
        print(f"PASS: {len(CASES)} CSV rows, exact/range/mode contracts, untouched inventory")

if __name__ == "__main__":
    main()
