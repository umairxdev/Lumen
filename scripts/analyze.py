"""Summarize WPF probe stage latencies. Reads synthetic workloads only."""
import csv
import math
import pathlib
import sys
from collections import defaultdict

root = pathlib.Path(sys.argv[1])
prefix = sys.argv[2] if len(sys.argv) > 2 else "probe"
timing = "stages.csv" if prefix == "probe" else prefix + "-stages.csv"
def rows(name):
    with (root/name).open(encoding="utf-8-sig", newline="") as f:
        yield from csv.DictReader(f)

spans = defaultdict(dict)
for row in rows(timing):
    spans[row["cycle"]][row["stage"]] = float(row["ms"])
metrics = defaultdict(list)
worst = []
for row in rows(prefix + ".csv"):
    if row["valid"] != "1" or row["workload"] not in {"mixed","file"}:
        continue
    n = int(row["n"])
    times = spans["q" + str(n)]
    if not all(x in times for x in ["input","merged","bound","fit"]):
        continue
    total = float(row["ms"])
    values = {"input":times["input"], "sourcing":times["merged"]-times["input"], "fit":times["fit"]-times["merged"],
              "list update":times["bound"]-times["fit"], "until render":total-times["bound"],"total":total}
    if "drawTime" in times:
        values["row rendering"]=times["drawTime"]
        values["rows drawn"]=times["drawCount"]
    for k,v in values.items():
        metrics[k].append(v)
    metrics["case "+str((n-1)%16)].append(total)
    worst.append((total,n,values))
print(f"{'stage':20} {'n':>6} {'median':>9} {'p95':>9} {'p99':>9} {'max':>9}")
for name,items in metrics.items():
    items.sort()
    vals = [items[math.ceil(len(items)*p)-1] for p in (.5,.95,.99,1)]
    print(f"{name:20} {len(items):6}", " ".join(f"{v:9.2f}" for v in vals))
for _,n,v in sorted(worst,reverse=True)[:5]:
    print(n," ".join(f"{k}={value:.1f}" for k,value in v.items()))

