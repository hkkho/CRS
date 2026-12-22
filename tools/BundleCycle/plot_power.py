"""Plot the offline --power-map or --circular output. Requires numpy, pandas and matplotlib."""
import argparse
from pathlib import Path
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd


def render(source, output):
    data = pd.read_csv(source)
    scenarios = {name: part.set_index('index').sort_index()
                 for name, part in data.groupby('scenario', sort=False)}
    reference = scenarios['target'].roubenMW
    edge = scenarios['target'].edge == 1
    assert edge.sum() == 60 and abs(reference.sum() - 2064) < 1e-6
    for name, frame in scenarios.items():
        slots = frame.filter(regex='^slot')
        if (list(frame.index) != list(range(380)) or slots.shape[1] != 12 or
                not np.allclose(frame.channelMW, slots.sum(axis=1), atol=1e-9, rtol=0) or
                abs(frame.channelMW.sum() - 2064) > 1e-6):
            raise ValueError(f'Incomplete or inconsistent data for {name}')
        power = frame.channelMW
        rms = np.sqrt(np.mean((power / reference - 1) ** 2))
        print(f'{name:18} edge {power[edge].mean():.3f} MW  peak {power.max():.3f} MW  '
              f'RMS {rms:.2%}  peak bundle {slots.max().max()*1000:.1f} kW')
    fig = plt.figure(figsize=(13, 8.7), layout='constrained', facecolor='#fafbfc')
    grid = fig.add_gridspec(2, 6, height_ratios=[1.3, 1])
    maps = [('Game design target', scenarios['target'].channelMW),
            ('Published shape', reference),
            ('New physics, fixed exposure', scenarios['slabTransport'].channelMW)]
    circular = 'circularFit' in scenarios
    if circular:
        maps = [('Circular, original exposure', scenarios['circularEnds'].channelMW),
                ('Published shape', reference),
                ('Circular, fitted exposure', scenarios['circularFit'].channelMW)]
    fig.suptitle('Channel power at 2,064 MW   /   time-average core', fontsize=18, weight='bold')
    for n, (label, power) in enumerate(maps):
        ax = fig.add_subplot(grid[0, 2*n:2*n+2])
        cells = np.full((22, 22), np.nan)
        cells[frame.row, frame.column] = power
        im = ax.imshow(cells, vmin=2.7, vmax=7.4, cmap='viridis', interpolation='nearest')
        ax.set_title(label, fontsize=13, weight='bold')
        ax.set_axis_off()
        ax.text(.5, -.075, f'Edge mean {power[edge].mean():.2f} MW   /   Peak {power.max():.2f} MW',
                ha='center', va='top', transform=ax.transAxes)
    fig.colorbar(im, ax=fig.axes[:3], label='Channel power (MW)', shrink=.85)
    radial = fig.add_subplot(grid[1, :3])
    axial = fig.add_subplot(grid[1, 3:])
    radius = np.hypot(frame.row - 10.5, frame.column - 10.5) * .28575
    bins = pd.cut(radius, bins=np.arange(0, 3.46, .28575))
    x = radius.groupby(bins, observed=True).mean()
    profiles = [('target', 'Game target', '#97470b'), ('rouben', 'Published', '#202936'),
                               ('slabTransport', 'New physics', '#087e83'), ('publishedFit', 'Fit trial', '#7959ab')]
    if circular:
        profiles = [('slabTransport', 'Slabs', '#97470b'), ('rouben', 'Published', '#202936'),
                    ('circularEnds', 'Circular', '#087e83'), ('circularFit', 'Fitted', '#7959ab')]
    for name, label, color in profiles:
        power = reference if name == 'rouben' else scenarios[name].channelMW
        radial.plot(x, power.groupby(bins, observed=True).mean(), '.-', color=color, label=label, lw=2, ms=8)
        if name != 'rouben':
            axial.plot(range(1, 13), scenarios[name].filter(regex='^slot').sum()/20.64, '.-',
                       label=label, color=color, lw=2, ms=8)
    for ax, title, xlabel, ylabel in [(radial, 'Radial profile', 'Radius from centre (m)', 'Mean channel power (MW)'),
                                      (axial, 'Axial profile', 'Physical bundle position', 'Share of total power (%)')]:
        ax.set(title=title, xlabel=xlabel, ylabel=ylabel)
        ax.spines[['top', 'right']].set_visible(False)
        ax.grid(axis='y', alpha=.25)
        ax.legend(frameon=False, fontsize=9, ncol=2)
    axial.set_xticks(range(1, 13))
    fig.supxlabel('Published shape estimated from B. Rouben, Introduction to Reactor Physics, slide 141. '
                  'The fit trial uses this radial target. Model runs use half-filled zones.', fontsize=9)
    fig.savefig(output, dpi=160)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    render(args.source, args.output)
