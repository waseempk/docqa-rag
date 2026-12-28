import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'

export type Series = { key: string; name: string; color: string; values: number[] }
type Props = {
  title: string
  labels: string[] // one for each point in time
  series: Series[]
  format: (value: number) => string
}

const HEIGHT = 240
const TOP = 12
const BOTTOM = 28

/** Round steps that reach at least the highest value: 0, 500, 1,000, 1,500. */
function ticksFor(max: number): number[] {
  if (max <= 0) return [0]
  const rough = max / 4
  const power = 10 ** Math.floor(Math.log10(rough))
  const step = [1, 2, 2.5, 5, 10].map(m => m * power).find(s => s >= rough)!
  const count = Math.ceil(max / step - 1e-9)
  return Array.from({ length: count + 1 }, (_, i) => Number((i * step).toPrecision(12)))
}

export default function LineChart({ title, labels, series, format }: Props) {
  const box = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(0)
  const [at, setAt] = useState<number | null>(null)

  useEffect(() => {
    const observer = new ResizeObserver(([entry]) => setWidth(entry.contentRect.width))
    observer.observe(box.current!)
    return () => observer.disconnect()
  }, [])

  const last = labels.length - 1
  const ticks = ticksFor(Math.max(0, ...series.flatMap(s => s.values)))
  const top = ticks[ticks.length - 1] || 1
  const left = 14 + 7.5 * Math.max(...ticks.map(t => format(t).length))
  const right = 16
  const x = (i: number) => last === 0 ? (left + width - right) / 2 : left + (i / last) * (width - left - right)
  const y = (value: number) => TOP + (1 - value / top) * (HEIGHT - TOP - BOTTOM)

  // As many dates as fit. The last one is always there, so the one before it may have to go.
  const every = Math.max(1, Math.ceil(labels.length / Math.max(2, Math.floor((width - left) / 75))))
  const shown = labels.map((_, i) => i).filter(i => i === last || (i % every === 0 && last - i >= every * 0.7))

  function follow(event: PointerEvent) {
    const position = event.clientX - box.current!.getBoundingClientRect().left
    setAt(last === 0 ? 0 : Math.min(last, Math.max(0, Math.round((position - left) / (width - left - right) * last))))
  }

  function onKey(event: KeyboardEvent) {
    const step = event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0
    if (event.key === 'Escape') setAt(null)
    if (step === 0) return
    event.preventDefault()
    setAt(current => Math.min(last, Math.max(0, (current ?? (step > 0 ? -1 : last + 1)) + step)))
  }

  const point = at === null ? null : Math.min(at, last)
  const rows = point === null ? [] : series.map(s => ({ ...s, value: s.values[point] })).sort((a, b) => b.value - a.value)

  return (
    <figure className="chart">
      <figcaption>{title}</figcaption>
      <div ref={box} className="plot" tabIndex={0} role="group" aria-label={`${title}. Use the arrow keys to read the values.`}
        onPointerMove={follow} onPointerDown={follow} onPointerLeave={() => setAt(null)} onKeyDown={onKey} onBlur={() => setAt(null)}>
        {width > 0 && (
          <svg width={width} height={HEIGHT} aria-hidden="true">
            {ticks.map(t => (
              <g key={t}>
                <line x1={left} x2={width - right} y1={y(t)} y2={y(t)} className={t === 0 ? 'axis' : 'grid'} />
                <text x={left - 8} y={y(t)} dy="0.32em" textAnchor="end">{format(t)}</text>
              </g>
            ))}
            {shown.map(i => (
              <text key={i} x={x(i)} y={HEIGHT - 8} textAnchor={last === 0 ? 'middle' : i === last ? 'end' : i === 0 ? 'start' : 'middle'}>{labels[i]}</text>
            ))}
            {point !== null && <line x1={x(point)} x2={x(point)} y1={TOP} y2={HEIGHT - BOTTOM} className="axis" />}
            {series.map(s => (
              <g key={s.key}>
                <polyline points={s.values.map((v, i) => `${x(i)},${y(v)}`).join(' ')} fill="none" stroke={s.color} strokeWidth="2" strokeLinejoin="round" strokeLinecap="round" />
                {(point !== null || last === 0) && <circle cx={x(point ?? 0)} cy={y(s.values[point ?? 0])} r="4.5" fill={s.color} className="dot" />}
              </g>
            ))}
          </svg>
        )}
        {point !== null && (
          <div className="tip" role="status" style={x(point) > width / 2 ? { right: width - x(point) + 12 } : { left: x(point) + 12 }}>
            <p>{labels[point]}</p>
            {rows.map(r => (
              <div key={r.key}><i style={{ background: r.color }} /><strong>{format(r.value)}</strong><span>{r.name}</span></div>
            ))}
          </div>
        )}
      </div>
    </figure>
  )
}
