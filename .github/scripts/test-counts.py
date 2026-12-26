"""Export TRX counts for the RC summary and reject empty test selections."""

import os
from pathlib import Path
import xml.etree.ElementTree as ET


totals = dict.fromkeys(("passed", "failed", "notExecuted", "executed"), 0)
for path in Path("artifacts/test-results").glob("*.trx"):
    counters = ET.parse(path).find(".//{*}ResultSummary/{*}Counters")
    if counters is None:
        raise SystemExit(f"Missing TRX counters in {path}")
    for key in totals:
        totals[key] += int(counters.attrib[key])

with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
    print("counts={passed} / {failed} / {notExecuted}".format(**totals), file=output)

if not totals["executed"]:
    raise SystemExit("No tests executed. Check the test filter and TRX output.")
if totals["failed"]:
    raise SystemExit("The TRX report contains failed tests.")
