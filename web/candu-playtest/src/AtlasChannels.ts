import { channelViews } from "./AtlasLabels";
import { renderComparison } from "./AtlasComparison";
import { peakBundleKw, ripplePercent, type TimeMapMode } from "./timeMapPresentation";
import { gridCoordinateLabel } from "./channelCoordinates";
import type { CanduChannelSnapshot, CanduSnapshot } from "./protocol";
import { channelWatts } from "./studio/powerReadings";

const columns = ["Channel", "Power", "Peak bundle", "Burnup", "Ripple"] as const;
const pageSize = 5;

function reading(snapshot: CanduSnapshot, channel: CanduChannelSnapshot) {
  return {
    id: channel.channelIndex,
    label: gridCoordinateLabel(channel),
    values: [channel.gridRow * 100 + channel.gridColumn, channelWatts(snapshot, channel) / 1000,
      peakBundleKw(channel), channel.averageBurnupMwdPerKg, ripplePercent(snapshot, channel)],
  };
}
type Reading = ReturnType<typeof reading>;
function format(row: Reading, column: number): string {
  if (!column) return row.label;
  const value = row.values[column];
  return Number.isFinite(value) ? value.toFixed(column === 3 ? 2 : column === 4 ? 1 : 0) + (column === 4 ? "%" : "") : "—";
}

/** Browsing changes the inspected channel only. DemoView owns every fuel command. */
export class AtlasChannels {
  readonly element = document.createElement("section");
  private readonly pin = document.createElement("button");
  private readonly browse = document.createElement("button");
  private readonly pair = document.createElement("div");
  private readonly list = document.createElement("div");
  private snapshot?: CanduSnapshot;
  private selected?: CanduChannelSnapshot;
  private pinned?: number;
  onViewChange?: (name: string) => void;
  private updateView(): void {
    this.onViewChange?.(!this.list.hidden ? channelViews.channels : this.hasPin ? channelViews.compare : channelViews.inspect);
  }
  onPinChange?: () => void;
  get hasPin(): boolean { return this.pinned !== undefined; }
  private column = 0;
  private mode: TimeMapMode = "power";
  private descending = false;
  private page = 0;

  constructor(private readonly root: HTMLElement, private readonly select: (id: number) => void) {
    this.element.className = "atlas-channels";
    this.element.setAttribute("aria-label", "Channel comparison");
    this.pin.type = this.browse.type = "button";
    this.pin.onclick = () => {
      this.pinned = this.pinned === undefined ? this.selected?.channelIndex : undefined;
      this.draw();
      this.onPinChange?.();
    };
    this.browse.textContent = channelViews.channels;
    this.browse.setAttribute("aria-controls", "atlas-list");
    this.browse.setAttribute("aria-expanded", "false");
    this.browse.onclick = () => {
      this.showList(this.list.hidden);
    };
    this.pair.className = "atlas-pair";
    this.pair.tabIndex = 0;
    this.pair.setAttribute("role", "region");
    this.pair.setAttribute("aria-label", "Live channel comparison");
    this.list.id = "atlas-list";
    this.list.hidden = true;
    this.list.innerHTML = '<table aria-label="Channel readings"><thead><tr>' +
      columns.map((label, i) => '<th scope="col"><button type="button" data-sort="' + i + '">' + label + '</button></th>').join("") +
      '</tr></thead><tbody></tbody></table><small>kW · MWd/kg · Ripple as % of reference</small>' +
      '<div><button type="button" data-page="-1">Previous</button><span role="status"></span><button type="button" data-page="1">Next</button></div>';
    this.list.onclick = event => {
      const button = (event.target as Element).closest("button");
      if (!button) return;
      const { sort, page, pick } = button.dataset;
      if (pick !== undefined) {
        this.showList(false);
        this.select(Number(pick));
        this.browse.focus({ preventScroll: true });
        return;
      }
      if (sort !== undefined) {
        const next = Number(sort);
        this.descending = next === this.column ? !this.descending : next !== 0;
        this.column = next;
        this.page = 0;
      } else if (page) this.page += Number(page);
      this.drawList();
    };
    this.element.append(this.pin, this.browse, this.pair, this.list);
  }

  showList(open: boolean): void {
    this.browse.setAttribute("aria-expanded", String(open));
    this.browse.textContent = open ? "Close list" : channelViews.channels;
    this.list.hidden = !open;
    this.pair.hidden = open || this.pinned === undefined;
    this.updateView();
    if (open) this.drawList();
  }

  close(): void {
    this.showList(false);
    this.pinned = undefined;
    this.draw();
  }

  update(snapshot: CanduSnapshot, selected?: CanduChannelSnapshot, mode: TimeMapMode = "power"): void {
    if (this.mode !== mode) {
      this.mode = mode;
      this.column = mode === "burnup" ? 3 : mode === "ripple" ? 4 : mode === "bundle-power" ? 2 : mode === "power" ? 1 : 0;
      this.descending = this.column !== 0;
      this.page = 0;
    }
    const changed = this.selected?.channelIndex !== selected?.channelIndex;
    this.snapshot = snapshot;
    this.selected = selected;
    if (changed && !this.list.hidden) this.showList(false);
    this.draw();
  }

  private markPin(): void {
    const old = this.root.querySelector("[data-atlas-pin]");
    const next = this.pinned === undefined ? null : this.root.querySelector('.arcade-map [data-channel="' + this.pinned + '"]');
    if (old !== next) {
      old?.removeAttribute("data-atlas-pin");
      next?.setAttribute("data-atlas-pin", "");
    }
  }

  private draw(): void {
    const snapshot = this.snapshot, selected = this.selected;
    if (!snapshot || !selected) return;
    const pinned = this.pinned === undefined ? undefined : snapshot.core.channels.find(c => c.channelIndex === this.pinned);
    this.pinned = pinned?.channelIndex;
    this.markPin();
    this.updateView();
    this.pin.textContent = pinned ? "Unpin " + gridCoordinateLabel(pinned) : channelViews.compare;
    this.pin.setAttribute("aria-pressed", String(!!pinned));
    this.pair.hidden = !pinned || !this.list.hidden;
    if (!pinned) this.pair.replaceChildren();
    if (pinned && pinned === selected) {
      this.pair.textContent = "Choose a second channel on the map or in Channels.";
    } else if (pinned) {
      renderComparison(this.pair, snapshot, selected, pinned, this.mode, () => {
        this.pinned = selected.channelIndex;
        this.select(pinned.channelIndex);
      });
    }
    if (!this.list.hidden) this.drawList();
  }

  private drawList(): void {
    const snapshot = this.snapshot;
    if (!snapshot) return;
    const rows = snapshot.core.channels.map(c => reading(snapshot, c));
    const key = this.column;
    rows.sort((a, b) => {
      const left = a.values[key], right = b.values[key];
      if (!Number.isFinite(left) || !Number.isFinite(right))
        return Number(Number.isFinite(right)) - Number(Number.isFinite(left)) || a.id - b.id;
      return (left - right) * (this.descending ? -1 : 1) || a.id - b.id;
    });
    const last = Math.max(0, Math.ceil(rows.length / pageSize) - 1);
    this.page = Math.max(0, Math.min(this.page, last));
    const start = this.page * pageSize;
    const table = this.list.querySelector("table")!;
    Array.from(table.rows[0].cells).forEach((th, i) => {
      const direction = this.descending ? "descending" : "ascending";
      if (i === key) th.setAttribute("aria-sort", direction);
      else th.removeAttribute("aria-sort");
      th.firstElementChild!.textContent = columns[i] + (i === key ? this.descending ? " ↓" : " ↑" : "");
    });
    const body = table.tBodies[0];
    const visible = rows.slice(start, start + pageSize);
    while (body.rows.length > visible.length) body.deleteRow(-1);
    visible.forEach((row, i) => {
      const tr = body.rows[i] ?? body.insertRow();
      if (!tr.cells.length) tr.innerHTML = '<th scope="row"><button type="button"></button></th>' + "<td></td>".repeat(columns.length - 1);
      const pick = tr.querySelector("button")!;
      pick.dataset.pick = String(row.id);
      pick.textContent = row.label;
      pick.setAttribute("aria-pressed", String(row.id === this.selected?.channelIndex));
      for (let j = 1; j < columns.length; j++) tr.cells[j].textContent = format(row, j);
    });
    this.list.querySelector("span")!.textContent = (start + 1) + "–" + (start + visible.length) + " of " + rows.length;
    this.list.querySelector<HTMLButtonElement>('[data-page="-1"]')!.disabled = this.page === 0;
    this.list.querySelector<HTMLButtonElement>('[data-page="1"]')!.disabled = this.page === last;
  }
}
