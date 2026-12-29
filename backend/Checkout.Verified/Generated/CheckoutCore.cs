// Dafny program Checkout.dfy compiled into C#
// To recompile, you will need the libraries
//     System.Runtime.Numerics.dll System.Collections.Immutable.dll
// but the 'dotnet' tool in .NET should pick those up automatically.
// Optionally, you may want to include compiler switches like
//     /debug /nowarn:162,164,168,183,219,436,1717,1718

using System;
using System.Numerics;
using System.Collections;
[assembly: DafnyAssembly.DafnySourceAttribute(@"// dafny 4.11.0.0
// Command-line arguments: translate cs spec/Checkout.dfy --output backend/Checkout.Verified/Generated/CheckoutCore.cs
// Checkout.dfy


module CheckoutCore {
  const PointValue: int := 100
  const MaxDiscountPct: int := 50
  const TaxBps: int := 1800

  predicate ValidLine(l: Line)
    decreases l
  {
    l.sku >= 0 &&
    l.qty >= 0 &&
    l.unitPrice >= 0
  }

  function Min(a: int, b: int): int
    decreases a, b
  {
    if a <= b then
      a
    else
      b
  }

  function Subtotal(lines: seq<Line>): int
    requires forall i: int {:trigger lines[i]} :: 0 <= i < |lines| ==> ValidLine(lines[i])
    ensures Subtotal(lines) >= 0
    decreases lines
  {
    if |lines| == 0 then
      0
    else
      var last: Line := lines[|lines| - 1]; assert ValidLine(last); lemma_MulLeMono(0, last.qty, last.unitPrice); Subtotal(lines[..|lines| - 1]) + last.qty * last.unitPrice
  }

  function Cap(subtotal: int): int
    requires subtotal >= 0
    decreases subtotal
  {
    subtotal * MaxDiscountPct / 100
  }

  function PercentOff(subtotal: int, pct: int): int
    requires subtotal >= 0 && 0 <= pct <= 100
    decreases subtotal, pct
  {
    subtotal * pct / 100
  }

  function PromoApplied(subtotal: int, pct: int, flat: int): int
    requires subtotal >= 0 && 0 <= pct <= 100 && flat >= 0
    decreases subtotal, pct, flat
  {
    Min(PercentOff(subtotal, pct) + flat, Cap(subtotal))
  }

  function PointsApplied(subtotal: int, pct: int, flat: int, requested: int): int
    requires subtotal >= 0 && 0 <= pct <= 100 && flat >= 0 && requested >= 0
    decreases subtotal, pct, flat, requested
  {
    lemma_PromoWithinCap(subtotal, pct, flat);
    Min(requested, (Cap(subtotal) - PromoApplied(subtotal, pct, flat)) / PointValue)
  }

  function Gst(net: int): int
    requires net >= 0
    decreases net
  {
    net * TaxBps / 10000
  }

  method Quote(subtotal: int, percentDiscount: int, flatCoupon: int, walletPoints: int, pointsToRedeem: int)
      returns (promo: int, pointsUsed: int, net: int, tax: int, payable: int, remainingPoints: int)
    requires subtotal >= 0
    requires 0 <= percentDiscount <= 100
    requires flatCoupon >= 0
    requires walletPoints >= 0
    requires 0 <= pointsToRedeem <= walletPoints
    ensures net >= 0 && tax >= 0 && payable >= 0
    ensures net == subtotal - promo - pointsUsed * PointValue
    ensures payable == net + tax
    ensures 0 <= promo && 0 <= pointsUsed
    ensures promo + pointsUsed * PointValue <= Cap(subtotal)
    ensures pointsUsed <= pointsToRedeem
    ensures remainingPoints == walletPoints - pointsUsed && remainingPoints >= 0
    ensures promo == PromoApplied(subtotal, percentDiscount, flatCoupon)
    ensures pointsUsed == PointsApplied(subtotal, percentDiscount, flatCoupon, pointsToRedeem)
    ensures tax == Gst(net)
    decreases subtotal, percentDiscount, flatCoupon, walletPoints, pointsToRedeem
  {
    lemma_PromoWithinCap(subtotal, percentDiscount, flatCoupon);
    var cap := subtotal * MaxDiscountPct / 100;
    var percentOff := subtotal * percentDiscount / 100;
    promo := if percentOff + flatCoupon > cap then cap else percentOff + flatCoupon;
    var headroomPoints := (cap - promo) / PointValue;
    pointsUsed := if pointsToRedeem > headroomPoints then headroomPoints else pointsToRedeem;
    net := subtotal - promo - pointsUsed * PointValue;
    tax := net * TaxBps / 10000;
    payable := net + tax;
    remainingPoints := walletPoints - pointsUsed;
  }

  function Demand(lines: seq<Line>, sku: int): int
    requires forall i: int {:trigger lines[i]} :: 0 <= i < |lines| ==> ValidLine(lines[i])
    ensures Demand(lines, sku) >= 0
    decreases lines, sku
  {
    if |lines| == 0 then
      0
    else
      var last: Line := lines[|lines| - 1]; assert ValidLine(last); Demand(lines[..|lines| - 1], sku) + if last.sku == sku then last.qty else 0
  }

  predicate Available(stock: seq<int>, lines: seq<Line>)
    requires forall i: int {:trigger lines[i]} :: 0 <= i < |lines| ==> ValidLine(lines[i])
    decreases stock, lines
  {
    forall s: int {:trigger stock[s]} {:trigger Demand(lines, s)} :: 
      0 <= s < |stock| ==>
        Demand(lines, s) <= stock[s]
  }

  method Reserve(stock: seq<int>, lines: seq<Line>)
      returns (ok: bool, newStock: seq<int>)
    requires forall s: int {:trigger stock[s]} :: 0 <= s < |stock| ==> stock[s] >= 0
    requires forall i: int {:trigger lines[i]} :: (0 <= i < |lines| ==> ValidLine(lines[i])) && (0 <= i < |lines| ==> lines[i].sku < |stock|)
    ensures |newStock| == |stock|
    ensures forall s: int {:trigger newStock[s]} :: 0 <= s < |newStock| ==> newStock[s] >= 0
    ensures ok <==> Available(stock, lines)
    ensures ok ==> forall s: int {:trigger Demand(lines, s)} {:trigger stock[s]} {:trigger newStock[s]} :: 0 <= s < |stock| ==> newStock[s] == stock[s] - Demand(lines, s)
    ensures !ok ==> newStock == stock
    decreases stock, lines
  {
    var cur := stock;
    var i := 0;
    while i < |lines|
      invariant 0 <= i <= |lines|
      invariant |cur| == |stock|
      invariant forall s: int {:trigger cur[s]} {:trigger stock[s]} {:trigger Demand(lines[..i], s)} :: (0 <= s < |stock| ==> Demand(lines[..i], s) <= stock[s]) && (0 <= s < |stock| ==> cur[s] == stock[s] - Demand(lines[..i], s))
      decreases |lines| - i
    {
      var l := lines[i];
      assert lines[..i + 1][..i] == lines[..i];
      if cur[l.sku] < l.qty {
        lemma_DemandPrefix(lines, i + 1, l.sku);
        return false, stock;
      }
      cur := cur[l.sku := cur[l.sku] - l.qty];
      i := i + 1;
    }
    assert lines[..|lines|] == lines;
    return true, cur;
  }

  method Refund(paid: int, subtotal: int, lineAmount: int, alreadyRefunded: int)
      returns (refund: int)
    requires subtotal > 0
    requires 0 <= lineAmount <= subtotal
    requires paid >= 0
    requires 0 <= alreadyRefunded <= paid
    ensures refund >= 0
    ensures alreadyRefunded + refund <= paid
    ensures refund * subtotal <= paid * lineAmount
    ensures refund == Min(paid * lineAmount / subtotal, paid - alreadyRefunded)
    decreases paid, subtotal, lineAmount, alreadyRefunded
  {
    var prorated := paid * lineAmount / subtotal;
    lemma_DivMulLe(paid * lineAmount, subtotal);
    refund := if prorated > paid - alreadyRefunded then paid - alreadyRefunded else prorated;
    if refund < prorated {
      lemma_MulLeMono(refund, prorated, subtotal);
    }
  }

  lemma lemma_MulDivLe(a: int, p: int, d: int)
    requires a >= 0 && 0 <= p <= d && d > 0
    ensures 0 <= a * p / d <= a
    decreases a, p, d
  {
    assert a * p <= a * d by {
      lemma_MulLeMono(p, d, a);
    }
    assert a * d / d == a;
  }

  lemma lemma_MulLeMono(x: int, y: int, k: int)
    requires 0 <= x <= y && k >= 0
    ensures x * k <= y * k
    decreases x, y, k
  {
  }

  lemma lemma_DivMulLe(n: int, d: int)
    requires n >= 0 && d > 0
    ensures n / d * d <= n
    decreases n, d
  {
  }

  lemma lemma_PromoWithinCap(subtotal: int, pct: int, flat: int)
    requires subtotal >= 0 && 0 <= pct <= 100 && flat >= 0
    ensures 0 <= Cap(subtotal) <= subtotal
    ensures 0 <= PercentOff(subtotal, pct) <= subtotal
    ensures 0 <= PromoApplied(subtotal, pct, flat) <= Cap(subtotal)
    decreases subtotal, pct, flat
  {
    lemma_MulDivLe(subtotal, MaxDiscountPct, 100);
    lemma_MulDivLe(subtotal, pct, 100);
  }

  lemma /*{:_inductionTrigger Demand(ls[..j], s)}*/ /*{:_induction ls, s}*/ lemma_DemandPrefix(ls: seq<Line>, j: int, s: int)
    requires forall i: int {:trigger ls[i]} :: 0 <= i < |ls| ==> ValidLine(ls[i])
    requires 0 <= j <= |ls|
    ensures Demand(ls[..j], s) <= Demand(ls, s)
    decreases |ls|
  {
    if j == |ls| {
      assert ls[..j] == ls;
    } else {
      ghost var init := ls[..|ls| - 1];
      assert init[..j] == ls[..j];
      lemma_DemandPrefix(init, j, s);
    }
  }

  datatype Line = Line(sku: int, qty: int, unitPrice: int)
}
")]

namespace Dafny {
  internal class ArrayHelpers {
    public static T[] InitNewArray1<T>(T z, BigInteger size0) {
      int s0 = (int)size0;
      T[] a = new T[s0];
      for (int i0 = 0; i0 < s0; i0++) {
        a[i0] = z;
      }
      return a;
    }
  }
} // end of namespace Dafny
internal static class FuncExtensions {
  public static Func<UResult> DowncastClone<TResult, UResult>(this Func<TResult> F, Func<TResult, UResult> ResConv) {
    return () => ResConv(F());
  }
  public static Func<U, UResult> DowncastClone<T, TResult, U, UResult>(this Func<T, TResult> F, Func<U, T> ArgConv, Func<TResult, UResult> ResConv) {
    return arg => ResConv(F(ArgConv(arg)));
  }
  public static Func<U1, U2, UResult> DowncastClone<T1, T2, TResult, U1, U2, UResult>(this Func<T1, T2, TResult> F, Func<U1, T1> ArgConv1, Func<U2, T2> ArgConv2, Func<TResult, UResult> ResConv) {
    return (arg1, arg2) => ResConv(F(ArgConv1(arg1), ArgConv2(arg2)));
  }
  public static Func<U1, U2, U3, UResult> DowncastClone<T1, T2, T3, TResult, U1, U2, U3, UResult>(this Func<T1, T2, T3, TResult> F, Func<U1, T1> ArgConv1, Func<U2, T2> ArgConv2, Func<U3, T3> ArgConv3, Func<TResult, UResult> ResConv) {
    return (arg1, arg2, arg3) => ResConv(F(ArgConv1(arg1), ArgConv2(arg2), ArgConv3(arg3)));
  }
  public static Func<U1, U2, U3, U4, UResult> DowncastClone<T1, T2, T3, T4, TResult, U1, U2, U3, U4, UResult>(this Func<T1, T2, T3, T4, TResult> F, Func<U1, T1> ArgConv1, Func<U2, T2> ArgConv2, Func<U3, T3> ArgConv3, Func<U4, T4> ArgConv4, Func<TResult, UResult> ResConv) {
    return (arg1, arg2, arg3, arg4) => ResConv(F(ArgConv1(arg1), ArgConv2(arg2), ArgConv3(arg3), ArgConv4(arg4)));
  }
}
// end of class FuncExtensions
namespace CheckoutCore {

  public partial class __default {
    public static bool ValidLine(CheckoutCore._ILine l) {
      return ((((l).dtor_sku).Sign != -1) && (((l).dtor_qty).Sign != -1)) && (((l).dtor_unitPrice).Sign != -1);
    }
    public static BigInteger Min(BigInteger a, BigInteger b)
    {
      if ((a) <= (b)) {
        return a;
      } else {
        return b;
      }
    }
    public static BigInteger Subtotal(Dafny.ISequence<CheckoutCore._ILine> lines) {
      BigInteger _0___accumulator = BigInteger.Zero;
    TAIL_CALL_START: ;
      if ((new BigInteger((lines).Count)).Sign == 0) {
        return (BigInteger.Zero) + (_0___accumulator);
      } else {
        CheckoutCore._ILine _1_last = (lines).Select((new BigInteger((lines).Count)) - (BigInteger.One));
        _0___accumulator = (((_1_last).dtor_qty) * ((_1_last).dtor_unitPrice)) + (_0___accumulator);
        Dafny.ISequence<CheckoutCore._ILine> _in0 = (lines).Take((new BigInteger((lines).Count)) - (BigInteger.One));
        lines = _in0;
        goto TAIL_CALL_START;
      }
    }
    public static BigInteger Cap(BigInteger subtotal) {
      return Dafny.Helpers.EuclideanDivision((subtotal) * (CheckoutCore.__default.MaxDiscountPct), new BigInteger(100));
    }
    public static BigInteger PercentOff(BigInteger subtotal, BigInteger pct)
    {
      return Dafny.Helpers.EuclideanDivision((subtotal) * (pct), new BigInteger(100));
    }
    public static BigInteger PromoApplied(BigInteger subtotal, BigInteger pct, BigInteger flat)
    {
      return CheckoutCore.__default.Min((CheckoutCore.__default.PercentOff(subtotal, pct)) + (flat), CheckoutCore.__default.Cap(subtotal));
    }
    public static BigInteger PointsApplied(BigInteger subtotal, BigInteger pct, BigInteger flat, BigInteger requested)
    {
      return CheckoutCore.__default.Min(requested, Dafny.Helpers.EuclideanDivision((CheckoutCore.__default.Cap(subtotal)) - (CheckoutCore.__default.PromoApplied(subtotal, pct, flat)), CheckoutCore.__default.PointValue));
    }
    public static BigInteger Gst(BigInteger net) {
      return Dafny.Helpers.EuclideanDivision((net) * (CheckoutCore.__default.TaxBps), new BigInteger(10000));
    }
    public static void Quote(BigInteger subtotal, BigInteger percentDiscount, BigInteger flatCoupon, BigInteger walletPoints, BigInteger pointsToRedeem, out BigInteger promo, out BigInteger pointsUsed, out BigInteger net, out BigInteger tax, out BigInteger payable, out BigInteger remainingPoints)
    {
      promo = BigInteger.Zero;
      pointsUsed = BigInteger.Zero;
      net = BigInteger.Zero;
      tax = BigInteger.Zero;
      payable = BigInteger.Zero;
      remainingPoints = BigInteger.Zero;
      BigInteger _0_cap;
      _0_cap = Dafny.Helpers.EuclideanDivision((subtotal) * (CheckoutCore.__default.MaxDiscountPct), new BigInteger(100));
      BigInteger _1_percentOff;
      _1_percentOff = Dafny.Helpers.EuclideanDivision((subtotal) * (percentDiscount), new BigInteger(100));
      if (((_1_percentOff) + (flatCoupon)) > (_0_cap)) {
        promo = _0_cap;
      } else {
        promo = (_1_percentOff) + (flatCoupon);
      }
      BigInteger _2_headroomPoints;
      _2_headroomPoints = Dafny.Helpers.EuclideanDivision((_0_cap) - (promo), CheckoutCore.__default.PointValue);
      if ((pointsToRedeem) > (_2_headroomPoints)) {
        pointsUsed = _2_headroomPoints;
      } else {
        pointsUsed = pointsToRedeem;
      }
      net = ((subtotal) - (promo)) - ((pointsUsed) * (CheckoutCore.__default.PointValue));
      tax = Dafny.Helpers.EuclideanDivision((net) * (CheckoutCore.__default.TaxBps), new BigInteger(10000));
      payable = (net) + (tax);
      remainingPoints = (walletPoints) - (pointsUsed);
    }
    public static BigInteger Demand(Dafny.ISequence<CheckoutCore._ILine> lines, BigInteger sku)
    {
      BigInteger _0___accumulator = BigInteger.Zero;
    TAIL_CALL_START: ;
      if ((new BigInteger((lines).Count)).Sign == 0) {
        return (BigInteger.Zero) + (_0___accumulator);
      } else {
        CheckoutCore._ILine _1_last = (lines).Select((new BigInteger((lines).Count)) - (BigInteger.One));
        _0___accumulator = (((((_1_last).dtor_sku) == (sku)) ? ((_1_last).dtor_qty) : (BigInteger.Zero))) + (_0___accumulator);
        Dafny.ISequence<CheckoutCore._ILine> _in0 = (lines).Take((new BigInteger((lines).Count)) - (BigInteger.One));
        BigInteger _in1 = sku;
        lines = _in0;
        sku = _in1;
        goto TAIL_CALL_START;
      }
    }
    public static bool Available(Dafny.ISequence<BigInteger> stock, Dafny.ISequence<CheckoutCore._ILine> lines)
    {
      return Dafny.Helpers.Id<Func<Dafny.ISequence<BigInteger>, Dafny.ISequence<CheckoutCore._ILine>, bool>>((_0_stock, _1_lines) => Dafny.Helpers.Quantifier<BigInteger>(Dafny.Helpers.IntegerRange(BigInteger.Zero, new BigInteger((_0_stock).Count)), true, (((_forall_var_0) => {
        BigInteger _2_s = (BigInteger)_forall_var_0;
        return !(((_2_s).Sign != -1) && ((_2_s) < (new BigInteger((_0_stock).Count)))) || ((CheckoutCore.__default.Demand(_1_lines, _2_s)) <= ((_0_stock).Select(_2_s)));
      }))))(stock, lines);
    }
    public static void Reserve(Dafny.ISequence<BigInteger> stock, Dafny.ISequence<CheckoutCore._ILine> lines, out bool ok, out Dafny.ISequence<BigInteger> newStock)
    {
      ok = false;
      newStock = Dafny.Sequence<BigInteger>.Empty;
      Dafny.ISequence<BigInteger> _0_cur;
      _0_cur = stock;
      BigInteger _1_i;
      _1_i = BigInteger.Zero;
      while ((_1_i) < (new BigInteger((lines).Count))) {
        CheckoutCore._ILine _2_l;
        _2_l = (lines).Select(_1_i);
        if (((_0_cur).Select((_2_l).dtor_sku)) < ((_2_l).dtor_qty)) {
          bool _rhs0 = false;
          Dafny.ISequence<BigInteger> _rhs1 = stock;
          ok = _rhs0;
          newStock = _rhs1;
          return ;
        }
        _0_cur = Dafny.Sequence<BigInteger>.Update(_0_cur, (_2_l).dtor_sku, ((_0_cur).Select((_2_l).dtor_sku)) - ((_2_l).dtor_qty));
        _1_i = (_1_i) + (BigInteger.One);
      }
      bool _rhs2 = true;
      Dafny.ISequence<BigInteger> _rhs3 = _0_cur;
      ok = _rhs2;
      newStock = _rhs3;
      return ;
    }
    public static BigInteger Refund(BigInteger paid, BigInteger subtotal, BigInteger lineAmount, BigInteger alreadyRefunded)
    {
      BigInteger refund = BigInteger.Zero;
      BigInteger _0_prorated;
      _0_prorated = Dafny.Helpers.EuclideanDivision((paid) * (lineAmount), subtotal);
      if ((_0_prorated) > ((paid) - (alreadyRefunded))) {
        refund = (paid) - (alreadyRefunded);
      } else {
        refund = _0_prorated;
      }
      return refund;
    }
    public static BigInteger MaxDiscountPct { get {
      return new BigInteger(50);
    } }
    public static BigInteger PointValue { get {
      return new BigInteger(100);
    } }
    public static BigInteger TaxBps { get {
      return new BigInteger(1800);
    } }
  }

  public interface _ILine {
    bool is_Line { get; }
    BigInteger dtor_sku { get; }
    BigInteger dtor_qty { get; }
    BigInteger dtor_unitPrice { get; }
    _ILine DowncastClone();
  }
  public class Line : _ILine {
    public readonly BigInteger _sku;
    public readonly BigInteger _qty;
    public readonly BigInteger _unitPrice;
    public Line(BigInteger sku, BigInteger qty, BigInteger unitPrice) {
      this._sku = sku;
      this._qty = qty;
      this._unitPrice = unitPrice;
    }
    public _ILine DowncastClone() {
      if (this is _ILine dt) { return dt; }
      return new Line(_sku, _qty, _unitPrice);
    }
    public override bool Equals(object other) {
      var oth = other as CheckoutCore.Line;
      return oth != null && this._sku == oth._sku && this._qty == oth._qty && this._unitPrice == oth._unitPrice;
    }
    public override int GetHashCode() {
      ulong hash = 5381;
      hash = ((hash << 5) + hash) + 0;
      hash = ((hash << 5) + hash) + ((ulong)Dafny.Helpers.GetHashCode(this._sku));
      hash = ((hash << 5) + hash) + ((ulong)Dafny.Helpers.GetHashCode(this._qty));
      hash = ((hash << 5) + hash) + ((ulong)Dafny.Helpers.GetHashCode(this._unitPrice));
      return (int) hash;
    }
    public override string ToString() {
      string s = "CheckoutCore.Line.Line";
      s += "(";
      s += Dafny.Helpers.ToString(this._sku);
      s += ", ";
      s += Dafny.Helpers.ToString(this._qty);
      s += ", ";
      s += Dafny.Helpers.ToString(this._unitPrice);
      s += ")";
      return s;
    }
    private static readonly CheckoutCore._ILine theDefault = create(BigInteger.Zero, BigInteger.Zero, BigInteger.Zero);
    public static CheckoutCore._ILine Default() {
      return theDefault;
    }
    private static readonly Dafny.TypeDescriptor<CheckoutCore._ILine> _TYPE = new Dafny.TypeDescriptor<CheckoutCore._ILine>(CheckoutCore.Line.Default());
    public static Dafny.TypeDescriptor<CheckoutCore._ILine> _TypeDescriptor() {
      return _TYPE;
    }
    public static _ILine create(BigInteger sku, BigInteger qty, BigInteger unitPrice) {
      return new Line(sku, qty, unitPrice);
    }
    public static _ILine create_Line(BigInteger sku, BigInteger qty, BigInteger unitPrice) {
      return create(sku, qty, unitPrice);
    }
    public bool is_Line { get { return true; } }
    public BigInteger dtor_sku {
      get {
        return this._sku;
      }
    }
    public BigInteger dtor_qty {
      get {
        return this._qty;
      }
    }
    public BigInteger dtor_unitPrice {
      get {
        return this._unitPrice;
      }
    }
  }
} // end of namespace CheckoutCore
namespace _module {

} // end of namespace _module
