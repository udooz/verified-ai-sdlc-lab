export type Engine = 'verified' | 'naive'

export interface Product { sku: number; code: string; name: string; category: string; origin: string; priceCents: number; stock: number }
export interface Coupon { code: string; label: string; percent: number; flatCents: number }
export interface Line { sku: number; qty: number }

export interface VerifiedQuote {
  subtotal: number; cap: number; promoDiscount: number; pointsRequested: number; pointsUsed: number
  pointsDiscount: number; net: number; gst: number; payable: number; remainingPoints: number; capReached: boolean
}
export interface NaiveQuote {
  subtotal: number; promoDiscount: number; pointsUsed: number; pointsDiscount: number
  net: number; gst: number; payable: number; remainingPoints: number
}
export interface QuoteResponse {
  verified: VerifiedQuote; naive: NaiveQuote; canReserve: boolean; naiveCanReserve: boolean
  ledgerCorrupt: boolean; walletPoints: number
}
export interface OrderLine { sku: number; name: string; qty: number; unitPriceCents: number; refundedCents: number; refunded: boolean }
export interface Order {
  id: number; engine: Engine; placedAt: string; lines: OrderLine[]
  subtotal: number; payable: number; pointsUsed: number; refundedCents: number
}
export interface CartRequest { lines: Line[]; percentCode: string; flatCode: string; pointsToRedeem: number }

/** Pushed by the API over Server-Sent Events on every order, refund and reset. */
export interface StoreSnapshot { version: number; stock: number[]; wallet: number; ledgerCorrupt: boolean; orders: number }

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(`/api${path}`, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(init?.headers ?? {}) },
  })
  if (!res.ok) {
    const body = await res.json().catch(() => ({}))
    // 409 → { error }, 400 → ProblemDetails { title, detail, errors }
    throw new Error(body.error ?? body.detail ?? body.title ?? `${res.status} ${res.statusText}`)
  }
  return res.status === 204 ? (undefined as T) : res.json()
}

export const api = {
  catalog: () => call<Product[]>('/catalog'),
  coupons: () => call<Coupon[]>('/coupons'),
  orders: () => call<Order[]>('/orders'),
  quote: (req: CartRequest) => call<QuoteResponse>('/quote', { method: 'POST', body: JSON.stringify(req) }),
  place: (req: CartRequest, engine: Engine) =>
    call<Order>('/orders', { method: 'POST', body: JSON.stringify({ ...req, engine }) }),
  refund: (orderId: number, line: number) =>
    call<Order>(`/orders/${orderId}/lines/${line}/refund`, { method: 'POST' }),
  reset: () => call<void>('/reset', { method: 'POST' }),
}

/** Subscribe to live store snapshots. Returns the unsubscribe function. */
export function watchStore(onSnapshot: (s: StoreSnapshot) => void): () => void {
  const source = new EventSource('/api/events')
  source.addEventListener('store', e => onSnapshot(JSON.parse((e as MessageEvent).data)))
  return () => source.close()
}

export const usd = (cents: number) =>
  (cents / 100).toLocaleString('en-US', { style: 'currency', currency: 'USD', minimumFractionDigits: 2, maximumFractionDigits: 2 })
