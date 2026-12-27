"""Compare matched controls on seed 1002. Requires matplotlib."""
import json
from pathlib import Path
from matplotlib import pyplot as plt

root = Path(__file__).resolve().parents[2]
reports = [json.loads((root / f"benchmarks/feedback-v{v}.json").read_text()) for v in (1, 2)]
ink = "#173049"
fig, axes = plt.subplots(1, 2, figsize=(10, 4.6))
fig.subplots_adjust(top=.71, left=.21, right=.96, bottom=.21, wspace=.23)
fig.text(.05, .91, "Liquid-zone response before and after calibration", color=ink, fontsize=17, weight="bold")
fig.text(.05, .84, "Seed 1002    /    Days 3–10    /    No further fuelling", color=ink, fontsize=11)
labels = ["Refined, 12 h", "Refined, 3 h", "Full pitch, 3 h", "Default game, 3 h"]
for ax, key, title in zip(axes, ["capEvents", "maxChannelStepKw"],
                          ["Ticks at the fill limit (%)", "Largest channel change (kW)"]):
    for report, label, offset, color in zip(reports, ["Before", "After"], [-.17, .17], ["#b54e28", "#007c72"]):
        rows = [report["cases"][m] for m in ("base", "3h", "coarse-3h")] + [report["stock"]["1002"]["stock-3h"]]
        values = [r[key] * 100 / r["events"] if key == "capEvents" else r[key] for r in rows]
        bars = ax.barh([i + offset for i in range(4)], values, height=.29, color=color, label=label)
        ax.bar_label(bars, labels=[f"{n:.1f}" if n % 1 else str(int(n)) for n in values],
                     padding=4, color=color, fontsize=9)
    ax.set_xlim(0, 121 if key == "capEvents" else 185)
    ax.set_yticks(range(4), labels if ax == axes[0] else [""] * 4)
    ax.invert_yaxis()
    ax.set_title(title, fontsize=11, loc="left", color=ink, pad=10)
    ax.spines[:].set_visible(False)
    ax.tick_params(length=0, colors=ink, labelsize=9)
    ax.set_xticks([])
    ax.axvline(0, color="#aebcc6", linewidth=.8)
axes[0].legend(loc="lower left", bbox_to_anchor=(-.04, -.28), ncol=2, frameon=False, labelcolor=ink)
fig.text(.05, .045, "A tick counts if any zone moves eight percentage points. Refined runs include the corrected water placement.",
         color=ink, fontsize=9)
fig.savefig(root / "benchmarks/feedback-v2.png", dpi=150, bbox_inches="tight")
