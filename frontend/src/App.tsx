import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  GlassActionButton, GlassBadge, GlassButton, GlassButtonGroup, GlassButtonGroupItem, GlassButtonGroupText,
  GlassCard, GlassSlideToConfirm, GlassSurfaceProvider, GlassTabs,
} from '@/components/liquid-glass'
import { GlassSelect } from '@/components/liquid-glass/glass-select'
import { GlassToaster, toast } from '@/components/liquid-glass/glass-toast'
import { RangeSlider } from '@/components/liquid-glass/controls/RangeSlider'
import {
  api, usd, watchStore,
  type Coupon, type Engine, type Line, type NaiveQuote, type Order, type Product, type QuoteResponse,
} from '@/api'
import { GiftIcon, MinusIcon, PlusIcon, ResetIcon, ShieldIcon } from '@/icons'

interface Scenario { name: string; note: string; lines: Line[]; percentCode: string; flatCode: string; points: number }

// Live-demo presets: each one triggers a rule the naive engine breaks.
const SCENARIOS: Scenario[] = [
  { name: 'Negative total', note: 'Rule 1 · 40% + $50 flat on a $44.28 cart (book + maple syrup)',
    lines: [{ sku: 2, qty: 1 }, { sku: 4, qty: 1 }], percentCode: 'MEGA40', flatCode: 'FLAT50', points: 0 },
  { name: 'Cap + points', note: 'Rules 2–3 · polo dress at 40% off, 30 points requested against a 50% cap',
    lines: [{ sku: 5, qty: 1 }], percentCode: 'MEGA40', flatCode: '', points: 30 },
  { name: 'Refund after discount', note: 'Rule 5 · polo dress + book; place with each engine, then refund every line',
    lines: [{ sku: 5, qty: 1 }, { sku: 2, qty: 1 }], percentCode: 'FESTIVE10', flatCode: 'FLAT10', points: 30 },
  { name: 'Split-line oversell', note: 'Rule 4 · headphones twice as gift lines, stock 1. Run last',
    lines: [{ sku: 0, qty: 1 }, { sku: 0, qty: 1 }], percentCode: '', flatCode: '', points: 0 },
]

const RULES = [
  'Payable total is never negative',
  'Promos + points never exceed 50% of subtotal',
  'Points deducted equal points that bought a discount',
  'Stock reserved all-or-nothing, never below zero',
  'Refunds are prorated and never exceed what was paid',
]

type View = 'checkout' | 'orders'

export default function App() {
  const [view, setView] = useState<View>('checkout')
  const [catalog, setCatalog] = useState<Product[]>([])
  const [coupons, setCoupons] = useState<Coupon[]>([])
  const [orders, setOrders] = useState<Order[]>([])
  const [lines, setLines] = useState<Line[]>([{ sku: 1, qty: 1 }, { sku: 3, qty: 2 }])
  const [percentCode, setPercentCode] = useState<string | null>('FESTIVE10')
  const [flatCode, setFlatCode] = useState<string | null>(null)
  const [points, setPoints] = useState(0)
  const [quote, setQuote] = useState<QuoteResponse | null>(null)
  const [corrupt, setCorrupt] = useState(false)
  const [liveWallet, setLiveWallet] = useState(0)
  const [version, setVersion] = useState(0)

  const loadOrders = useCallback(() => api.orders().then(setOrders), [])

  useEffect(() => {
    api.coupons().then(setCoupons).catch(() => toast.error('API not reachable', { description: 'Start backend/Checkout.Api on :5080' }))
    api.catalog().then(setCatalog).catch(() => {})
    loadOrders().catch(() => {})
  }, [loadOrders])

  // .NET 10 Server-Sent Events: stock, wallet and the ledger flag stay live in every open tab.
  useEffect(() => watchStore(s => {
    setCatalog(c => c.map(p => ({ ...p, stock: s.stock[p.sku] ?? p.stock })))
    setCorrupt(s.ledgerCorrupt)
    setLiveWallet(Math.max(0, s.wallet))
    setVersion(s.version)
    loadOrders().catch(() => {})
  }), [loadOrders])

  const req = useMemo(
    () => ({ lines, percentCode: percentCode ?? '', flatCode: flatCode ?? '', pointsToRedeem: points }),
    [lines, percentCode, flatCode, points])

  useEffect(() => {
    if (lines.length === 0) { setQuote(null); return }
    let live = true
    api.quote(req).then(q => live && setQuote(q)).catch(() => live && setQuote(null))
    return () => { live = false }
  }, [req, version])

  const wallet = quote?.walletPoints ?? liveWallet

  const add = (sku: number, separate: boolean) => setLines(ls => {
    const i = ls.findIndex(l => l.sku === sku)
    if (separate || i < 0) return [...ls, { sku, qty: 1 }]
    return ls.map((l, j) => (j === i ? { ...l, qty: l.qty + 1 } : l))
  })
  const setQty = (i: number, qty: number) =>
    setLines(ls => (qty <= 0 ? ls.filter((_, j) => j !== i) : ls.map((l, j) => (j === i ? { ...l, qty } : l))))

  // Both engines throw on refusal, so the glass controls show their error state.
  const place = async (engine: Engine) => {
    const o = await api.place(req, engine)
    toast.success(`Order #${o.id} placed`, {
      description: `${engine === 'verified' ? 'Verified' : 'Naive'} engine · ${usd(o.payable)}`,
    })
    setLines([]); setPoints(0)
  }
  const refused = (e: unknown) => toast.error('Order refused', { description: (e as Error).message })

  const refund = async (orderId: number, line: number) => {
    try { await api.refund(orderId, line) } catch (e) { toast.error('Refund refused', { description: (e as Error).message }) }
  }

  const reset = async () => {
    await api.reset(); setLines([]); setPoints(0)
    toast('Demo state reset')
  }

  const load = (s: Scenario) => {
    setLines(s.lines); setPercentCode(s.percentCode || null); setFlatCode(s.flatCode || null)
    setPoints(Math.min(s.points, wallet || s.points)); setView('checkout')
  }

  const name = (sku: number) => catalog.find(p => p.sku === sku)?.name ?? `SKU ${sku}`
  const couponOptions = (pick: (c: Coupon) => boolean) =>
    [{ value: '', label: 'None' }, ...coupons.filter(pick).map(c => ({ value: c.code, label: `${c.code} · ${c.label}` }))]

  return (
    <GlassSurfaceProvider surface="hybrid">
      {/* The glass bends what is behind it: give it colour. Radial gradients are painted from the DOM. */}
      <div aria-hidden className="fixed inset-0 -z-10 bg-axis-ink bg-[radial-gradient(60rem_40rem_at_10%_-10%,#191970_0%,transparent_60%),radial-gradient(40rem_30rem_at_95%_10%,#c9873f55_0%,transparent_60%),radial-gradient(50rem_40rem_at_50%_120%,#3b3bb355_0%,transparent_60%)]" />
      <GlassToaster title="Notifications" />

      <div className="grid min-h-dvh grid-rows-[auto_auto_minmax(0,1fr)_auto]">
        {/* Top bar: name at one end, the screen's main control between, actions at the other. */}
        <header className="flex h-16 items-center gap-3 border-b border-white/10 px-4 sm:px-6">
          <a href="https://notes.sheikaxis.com" className="shrink-0 rounded-xl focus-visible:outline-2 focus-visible:outline-axis-copper" aria-label="Sheik Axis">
            <img src="/sheik-axis-monogram-reverse.png" alt="" width={40} height={40}
              className="size-10 object-contain drop-shadow-lg" />
          </a>
          <div className="min-w-0">
            <div className="text-xs font-semibold text-axis-sand">Sheik Axis · AI-SDLC workshop</div>
            <h1 className="truncate text-2xl">Verified checkout</h1>
          </div>
          <GlassTabs
            aria-label="View"
            className="mx-auto"
            value={view}
            onValueChange={setView}
            options={[{ value: 'checkout', label: 'Checkout' }, { value: 'orders', label: `Orders${orders.length ? ` (${orders.length})` : ''}` }]}
          />
          <GlassButton aria-label="Reset demo" className="w-10 !px-0" icon={<ResetIcon />} onClick={reset} />
        </header>

        {/* Scenario presets */}
        <section aria-label="Scenarios" className="flex flex-wrap gap-2 px-4 pt-4 sm:px-6">
          {SCENARIOS.map(s => (
            <GlassButton key={s.name} title={s.note} onClick={() => load(s)}>{s.name}</GlassButton>
          ))}
        </section>

        {corrupt && (
          <div role="alert" className="mx-4 mt-3 rounded-xl border border-axis-bad/40 bg-axis-bad/10 px-4 py-3 text-sm text-axis-bad sm:mx-6">
            <b>Shared stock ledger corrupted by the naive engine.</b> The verified core now refuses every order: its
            precondition <code>stock &gt;= 0</code> no longer holds. One unverified writer is enough to poison shared state.
            Reset the demo with the button in the top bar.
          </div>
        )}

        <main className="min-h-0 p-4 sm:p-6">
          {view === 'checkout' ? (
            <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_420px]">
              {/* Left: catalog, cart, offers */}
              <div className="grid min-w-0 content-start gap-4">
                <section aria-label="Catalog" className="grid grid-cols-[repeat(auto-fill,minmax(190px,1fr))] gap-3">
                  {catalog.map(p => (
                    <GlassCard key={p.sku} className="grid gap-1 rounded-2xl p-4">
                      <div className="text-xs font-semibold text-axis-sand">{p.category} · {p.origin}</div>
                      <div className="whitespace-nowrap font-mono text-[11px] opacity-60">{p.code}</div>
                      <div className="font-semibold">{p.name}</div>
                      <div className="text-lg font-bold">{usd(p.priceCents)}</div>
                      <div className={`text-sm ${p.stock < 0 ? 'font-bold text-axis-bad' : p.stock <= 1 ? 'font-semibold text-axis-copper' : 'opacity-70'}`}>
                        {p.stock < 0 ? `Oversold by ${-p.stock}` : `${p.stock} in stock`}
                      </div>
                      <GlassButtonGroup size="sm" aria-label={`Add ${p.name}`} className="mt-2 self-start">
                        <GlassButtonGroupItem onClick={() => add(p.sku, false)}>Add</GlassButtonGroupItem>
                        <GlassButtonGroupItem reveal="Gift line" onClick={() => add(p.sku, true)}><GiftIcon /></GlassButtonGroupItem>
                      </GlassButtonGroup>
                    </GlassCard>
                  ))}
                </section>

                <section aria-label="Cart" className="rounded-2xl border border-white/10 bg-white/5 p-4">
                  <h2 className="mb-3 text-xl">Cart</h2>
                  {lines.length === 0 ? <p className="text-sm opacity-70">Cart is empty. Add items or load a scenario.</p> : (
                    <ul className="grid gap-2">
                      {lines.map((l, i) => {
                        const p = catalog.find(x => x.sku === l.sku)
                        const split = lines.filter(x => x.sku === l.sku).length > 1
                        return (
                          <li key={i} className="flex items-center gap-3">
                            <span className="min-w-0 flex-1 truncate">
                              {name(l.sku)}
                              {split && <span className="ml-2 rounded bg-axis-copper/20 px-1.5 py-0.5 text-xs font-semibold text-axis-copper">split line</span>}
                            </span>
                            <GlassButtonGroup size="sm" aria-label={`Quantity of ${name(l.sku)}`}>
                              <GlassButtonGroupItem aria-label="Decrease" onClick={() => setQty(i, l.qty - 1)}><MinusIcon /></GlassButtonGroupItem>
                              <GlassButtonGroupText className="w-6">{l.qty}</GlassButtonGroupText>
                              <GlassButtonGroupItem aria-label="Increase" onClick={() => setQty(i, l.qty + 1)}><PlusIcon /></GlassButtonGroupItem>
                            </GlassButtonGroup>
                            <span className="w-24 text-right tabular-nums">{p ? usd(p.priceCents * l.qty) : '—'}</span>
                          </li>
                        )
                      })}
                    </ul>
                  )}
                </section>

                <section aria-label="Offers" className="grid gap-4 rounded-2xl border border-white/10 bg-white/5 p-4 sm:grid-cols-2">
                  <GlassSelect label="Percentage coupon" className="w-full" value={percentCode ?? ''}
                    onValueChange={v => setPercentCode(v || null)} options={couponOptions(c => c.percent > 0)} />
                  <GlassSelect label="Flat coupon" className="w-full" value={flatCode ?? ''}
                    onValueChange={v => setFlatCode(v || null)} options={couponOptions(c => c.flatCents > 0)} />
                  <div className="sm:col-span-2">
                    <RangeSlider label={`Redeem loyalty points (wallet ${wallet}, 1 point = $1)`} min={0} max={Math.max(wallet, 1)}
                      value={Math.min(points, wallet)} onChange={setPoints} color="#c9873f" />
                  </div>
                </section>
              </div>

              {/* Right: the two engines, same cart */}
              <aside aria-label="Quote" className="grid content-start gap-4">
                {quote ? (
                  <>
                    <VerifiedPanel q={quote} onPlace={() => place('verified')} onError={refused} />
                    <NaivePanel q={quote.naive} wallet={quote.walletPoints} canReserve={quote.naiveCanReserve}
                      verifiedCanReserve={quote.canReserve} onPlace={() => place('naive')} onError={refused} />
                  </>
                ) : <p className="rounded-2xl border border-white/10 bg-white/5 p-4 text-sm opacity-70">Add items to see a quote.</p>}
              </aside>
            </div>
          ) : (
            <Orders orders={orders} onRefund={refund} />
          )}
        </main>

        <footer className="border-t border-white/10 px-4 py-4 text-xs opacity-70 sm:px-6">
          spec/Checkout.dfy → <code>dafny verify</code> → <code>dafny translate cs</code> → Checkout.Verified (C#) → ASP.NET Core 10 → this UI.
          The proof covers the core; the adapter, the lock and the UI are tested, not proved.
        </footer>
      </div>
    </GlassSurfaceProvider>
  )
}

function Row({ label, value, bad }: { label: string; value: string; bad?: boolean }) {
  return (
    <div className={`flex justify-between gap-2 text-sm ${bad ? 'font-bold text-axis-bad' : ''}`}>
      <span>{label}</span><span className="tabular-nums">{value}</span>
    </div>
  )
}

function VerifiedPanel({ q, onPlace, onError }: { q: QuoteResponse; onPlace: () => Promise<void>; onError: (e: unknown) => void }) {
  const v = q.verified
  const kept = v.pointsRequested - v.pointsUsed
  const [resetKey, setResetKey] = useState(0)
  return (
    <section className="relative grid gap-1.5 rounded-2xl border border-axis-indigo/60 bg-axis-blue/30 p-4">
      <GlassBadge className="absolute -top-2 -right-2 bg-axis-blue text-white">Proved</GlassBadge>
      <h2 className="flex items-center gap-2 text-xl text-white"><span className="size-5"><ShieldIcon /></span>Dafny-verified</h2>
      <p className="mb-1 text-xs opacity-70">23 proof obligations · 0 errors</p>
      <Row label="Subtotal" value={usd(v.subtotal)} />
      <Row label="Promotions" value={`− ${usd(v.promoDiscount)}`} />
      <Row label={`Points (${v.pointsUsed} used)`} value={`− ${usd(v.pointsDiscount)}`} />
      <Row label="Net" value={usd(v.net)} />
      <Row label="Tax 18% on net" value={usd(v.gst)} />
      <div className="mt-1 flex justify-between border-t border-white/15 pt-2 text-lg font-bold">
        <span>Payable</span><span className="tabular-nums">{usd(v.payable)}</span>
      </div>
      <div className="grid gap-0.5 text-xs opacity-80">
        {v.capReached && <p>50% cap reached ({usd(v.cap)}).</p>}
        {kept > 0 && <p>{kept} requested points kept in the wallet: they could not buy any discount.</p>}
        {!q.canReserve && !q.ledgerCorrupt && <p>Not enough stock for the whole cart: the order will be refused, nothing reserved.</p>}
        {q.ledgerCorrupt && <p>Refusing to run: the stock ledger breaks the precondition.</p>}
        <p>Wallet after order: {v.remainingPoints} points</p>
      </div>
      <ul className="my-2 grid gap-1 text-xs">
        {RULES.map(r => <li key={r} className="before:mr-1 before:font-bold before:text-axis-sand before:content-['✓']">{r}</li>)}
      </ul>
      {/* The one action the screen exists for. */}
      <GlassActionButton
        material="tinted"
        className="w-full bg-axis-indigo text-white"
        pendingLabel="Placing"
        successLabel="Placed"
        errorLabel="Refused, press to retry"
        resetAfter={1600}
        resetKey={resetKey}
        onAction={onPlace}
        onActionError={e => { onError(e); setTimeout(() => setResetKey(k => k + 1), 2500) }}
      >
        Place verified order
      </GlassActionButton>
    </section>
  )
}

function NaivePanel({ q, wallet, canReserve, verifiedCanReserve, onPlace, onError }: {
  q: NaiveQuote; wallet: number; canReserve: boolean; verifiedCanReserve: boolean
  onPlace: () => Promise<void>; onError: (e: unknown) => void
}) {
  const cap = Math.floor(q.subtotal * 50 / 100)
  const discount = q.promoDiscount + q.pointsDiscount
  const correctGst = Math.floor(Math.max(q.net, 0) * 1800 / 10000)
  const issues = [
    q.net < 0 && `Rule 1 · total is negative (${usd(q.net)}): the customer is credited money`,
    discount > cap && `Rule 2 · discount ${usd(discount)} exceeds the 50% cap ${usd(cap)}`,
    discount > cap && q.pointsUsed > 0 && `Rule 3 · ${q.pointsUsed} points deducted although the cap was already exceeded`,
    canReserve && !verifiedCanReserve && 'Rule 4 · would accept this cart and oversell (split lines checked one by one)',
    q.gst !== correctGst && `Tax charged on the pre-discount subtotal (${usd(q.gst)})`,
  ].filter(Boolean) as string[]
  return (
    <section className="relative grid gap-1.5 rounded-2xl border border-axis-copper/50 bg-axis-copper/10 p-4">
      <GlassBadge className="absolute -top-2 -right-2 bg-axis-copper text-white">Naive</GlassBadge>
      <h2 className="text-xl text-axis-sand">AI-naive</h2>
      <p className="mb-1 text-xs opacity-70">compiles · passes happy-path tests · unverified</p>
      <Row label="Subtotal" value={usd(q.subtotal)} />
      <Row label="Promotions" value={`− ${usd(q.promoDiscount)}`} bad={discount > cap} />
      <Row label={`Points (${q.pointsUsed} used)`} value={`− ${usd(q.pointsDiscount)}`} bad={discount > cap && q.pointsUsed > 0} />
      <Row label="Net" value={usd(q.net)} bad={q.net < 0} />
      <Row label="Tax 18%" value={usd(q.gst)} bad={q.gst !== correctGst} />
      <div className={`mt-1 flex justify-between border-t border-white/15 pt-2 text-lg font-bold ${q.payable < 0 ? 'text-axis-bad' : ''}`}>
        <span>Payable</span><span className="tabular-nums">{usd(q.payable)}</span>
      </div>
      <p className="text-xs opacity-80">Wallet after order: {wallet - q.pointsUsed} points</p>
      {issues.length > 0 ? (
        <ul className="my-2 grid gap-1">
          {issues.map(i => <li key={i} className="rounded-lg bg-axis-bad/10 px-2 py-1.5 text-xs font-semibold text-axis-bad">{i}</li>)}
        </ul>
      ) : <p className="my-2 text-xs opacity-70">No visible bug on this cart. Try a scenario.</p>}
      {/* Shipping unverified code should take a deliberate gesture. */}
      <GlassSlideToConfirm
        className="w-full"
        fillClassName="bg-axis-copper text-white"
        pendingLabel="Shipping"
        successLabel="Shipped"
        errorLabel="Refused, slide to retry"
        resetAfter={1500}
        onConfirm={onPlace}
        onConfirmError={onError}
      >
        Slide to ship unverified order
      </GlassSlideToConfirm>
    </section>
  )
}

function Orders({ orders, onRefund }: { orders: Order[]; onRefund: (id: number, line: number) => void }) {
  if (orders.length === 0) return <p className="rounded-2xl border border-white/10 bg-white/5 p-4 text-sm opacity-70">No orders yet.</p>
  return (
    <div className="grid grid-cols-[repeat(auto-fill,minmax(340px,1fr))] gap-3">
      {orders.map(o => {
        const over = o.refundedCents > o.payable
        const verified = o.engine === 'verified'
        return (
          <article key={o.id} className={`rounded-2xl border bg-white/5 p-4 ${verified ? 'border-axis-indigo/60' : 'border-axis-copper/50'}`}>
            <header className="mb-2 flex flex-wrap items-baseline gap-2">
              <b>#{o.id}</b>
              <span className={`rounded px-1.5 py-0.5 text-xs font-bold ${verified ? 'bg-axis-indigo' : 'bg-axis-copper'}`}>
                {verified ? 'Dafny-verified' : 'AI-naive'}
              </span>
              <span className="text-sm opacity-80">
                paid {usd(o.payable)} · refunded <b className={over ? 'text-axis-bad' : ''}>{usd(o.refundedCents)}</b>
              </span>
            </header>
            {over && <div className="mb-2 rounded-lg bg-axis-bad/10 px-2 py-1.5 text-xs font-bold text-axis-bad">Refunded more than the customer paid</div>}
            {o.payable < 0 && <div className="mb-2 rounded-lg bg-axis-bad/10 px-2 py-1.5 text-xs font-bold text-axis-bad">Customer was credited money at checkout</div>}
            <ul className="grid gap-2">
              {o.lines.map((l, i) => (
                <li key={i} className="flex items-center justify-between gap-2 text-sm">
                  <span>{l.qty} × {l.name} <span className="opacity-60">({usd(l.unitPriceCents * l.qty)} list)</span></span>
                  {l.refunded
                    ? <span className="opacity-70">refunded {usd(l.refundedCents)}</span>
                    : <GlassButton size="sm" onClick={() => onRefund(o.id, i)}>Refund</GlassButton>}
                </li>
              ))}
            </ul>
          </article>
        )
      })}
    </div>
  )
}
