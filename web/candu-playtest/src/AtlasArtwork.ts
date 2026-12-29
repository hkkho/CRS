export function atlasWaves(): string {
  const waves = Array.from({length: 10}, (_, i) =>
    '<path d="M' + (70 + i * 13) + ' -20 C144 125 430 90 310 270 S220 445 410 ' + (466 + i * 10) +
    ' M-15 ' + (480 + i * 9) + ' Q140 550 ' + (60 + i * 9) + ' 825"/>').join("");
  return '<svg class="atlas-waves" viewBox="0 0 390 800" preserveAspectRatio="none" aria-hidden="true">' + waves + '</svg>';
}

/** Decorative cover print, independent of the selected starting seed. */
export function coverDial(): string {
  const palette = ["#67bbb4", "#88cec0", "#afdcc1", "#e4df9d", "#ffce72", "#f29965"];
  const cells = [];
  for (let y = -10; y <= 10; y++) {
    for (let x = -10; x <= 10; x++) {
      const radius = Math.hypot(x, y);
      if (radius > 10.4) continue;
      const band = Math.floor(5 - radius * .45 + Math.cos(x * .75 + y * .32) + .6 * Math.sin(y));
      const tone = palette[Math.max(0, Math.min(palette.length - 1, band))];
      cells.push('<rect x="' + (x * 10 - 4.5) + '" y="' + (y * 10 - 4.5) + '" width="9" height="9" rx="1.3" fill="' + tone + '"/>');
    }
  }
  return '<svg class="atlas-cover" viewBox="-126 -126 252 252" aria-hidden="true">' +
    '<circle r="119" fill="var(--paper)" stroke="var(--rule)" stroke-width="4"/>' +
    '<circle r="119" fill="none" stroke="var(--sea)" stroke-width="4" stroke-dasharray="474 800" transform="rotate(-90)"/>' +
    '<circle r="112" fill="none" stroke="var(--sea)" stroke-width=".65"/>' + cells.join("") + '</svg>';
}
