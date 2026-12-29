/** Line engravings for the console keys. The visible button text is the accessible name. */
const icons = {
  channels: "M3 4h7v7H3z M14 4h7v7h-7z M3 15h7v6H3z M14 15h7v6h-7z",
  log: "M5 3h14v18H5z M8 8h8 M8 12h8 M8 16h5",
  power: "M14 2 4 14h7l-1 8 10-13h-7z",
  "bundle-power": "M12 2 21 7v10l-9 5-9-5V7z M3 7l9 5 9-5 M12 12v10 M7.5 4.5l9 5v5",
  ripple: "M2 12h4l3-9 5 18 3-9h5",
  burnup: "M13 2c1 7-6 7-5 12-2-1-3-3-3-4-4 7 1 12 7 12s12-7 5-15c0 3-1 4-2 4 1-4 0-7-2-9Z M10 21q-2-2 2-7 4 5 2 7",
  "inlet-zones": "M12 2C9 7 5 10 5 15a7 7 0 0 0 14 0c0-5-4-8-7-13Z M5 14q3-3 7 0t7 0",
  "power-change": "M3 17l6-6 4 4 8-10 M14 5h7v7 M3 21h18",
  xenon: "M12 2 21 7v10l-9 5-9-5V7z M8 8l8 8 M16 8l-8 8",
  "fuel-history": "M3 11a9 9 0 1 1 2 7 M3 5v6h6 M12 7v5l4 3",
  zones: "M3 4h4v16H3z M10 4h4v16h-4z M17 4h4v16h-4z M3 12h4m3-4h4m3 8h4",
  chart: "M3 3v17h18 M6 15l4-6 4 3 7-8",
  start: "M6 3v18l15-9Z",
  tutorial: "M12 6Q7 3 2 5v14q5-2 10 1 5-3 10-1V5q-5-2-10 1v14",
  custom: "M2 6h4m4 0h12M2 12h12m4 0h4M2 18h6m4 0h10 M6 4h4v4H6z M14 10h4v4h-4z M8 16h4v4H8z",
  retry: "M4 4v6h6 M4 10a8.5 8.5 0 1 1 1 7",
  core: "M12 2 21 7v10l-9 5-9-5V7z M8 12h8 M12 8v8",
  home: "M3 11 12 3l9 8 M5 10v11h5v-7h4v7h5V10",
  queue: "M2 5h11v4H2z M2 15h7v4H2z M17 11v10m-5-5h10",
  remove: "M5 6h14v15H5z M3 6h18 M9 6V3h6v3 M9 10v7m6-7v7",
  submitted: "M3 12l6 6L21 5",
} as const;

export function keyIcon(name: keyof typeof icons): string {
  return `<svg class="key-art" viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" fill="none"
    stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${icons[name]}"/></svg>`;
}

/** Registered to the original 1672 x 941 landscape, with the same crop as its background. */
export function lakeshore(): string {
  const birds = [[0, 12, 1], [40, -10, .7], [71, 10, .82], [120, -16, .6], [152, -5, .54]];
  return `<div class="lake-scene" aria-hidden="true"><svg viewBox="0 0 1672 941">
    <circle class="stack-light" cx="1527" cy="74" r="4" fill="#fff6ce"/>
    <g class="gulls">${birds.map(([x,y,s],i) => `<g transform="translate(${x} ${y}) scale(${s})">
      <path class="wings" style="animation-delay:-${i * .37}s" d="M-17-4Q-7-6 0 0 7-8 16-6 7-5 0 4-8-3-17-4" fill="#112536"/>
    </g>`).join("")}</g>
    ${Array.from({length: 4}, (_, band) => `<g class="glints" style="animation-delay:-${band * 1.15}s">
      ${Array.from({length: 20}, (_, i) => {
        const x = 805 + (i * 73 + band * 41) % 520, y = 736 + (i * 19 + band * 32) % 114;
        return `<path d="M${x} ${y}l${6 + (i * 13) % 33} -1 -5 2Z" fill="#ffcd7c"/>`;
      }).join("")}</g>`).join("")}
  </svg></div>`;
}

/** One illustrated eight-bundle order. The adjacent text reports queue counts. */
export function fuelRail(): string {
  const bundles = Array.from({length: 8}, (_, i) => `<g transform="translate(${26 + i * 27} 12)">
    <rect width="25" height="18" rx="3" fill="url(#rail-steel)" stroke="#06141e"/>
    <path d="M2 4H23 M2 9H23 M2 14H23" stroke="#11232f" stroke-width="1.4"/>
    <path d="M4 1V17 M21 1V17" stroke="#cde4e9" stroke-width="1.6"/>
    <path d="M10 9H15" stroke="currentColor" stroke-width="2"/>
  </g>`).join("");
  return `<svg class="fuel-rail" viewBox="0 0 268 42" aria-hidden="true">
    <defs>
      <linearGradient id="rail-steel" x2="0" y2="1">
        <stop stop-color="#38556b"/><stop offset=".32" stop-color="#bed3da"/>
        <stop offset=".68" stop-color="#587688"/><stop offset="1" stop-color="#162b40"/>
      </linearGradient>
    </defs>
    <path d="M2 12H15L22 5H246L253 12H266V30H253L246 37H22L15 30H2Z" fill="#06141e" stroke="#426172"/>
    <path d="M25 9H243M25 33H243" stroke="#4f6b78"/>
    ${bundles}
    <path d="M7 16L12 21L7 26M14 16L19 21L14 26 M250 16L255 21L250 26M257 16L262 21L257 26"
      fill="none" stroke="currentColor" stroke-width="2"/>
    <path class="rail-flow" d="M25 9H243M25 33H243" stroke="currentColor" stroke-width="2" stroke-dasharray="21 33"/>
  </svg>`;
}
