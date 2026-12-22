using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class LoanState { public double Principal, Interest, Installment, Taken, Rescues; }

    /// <summary>src/sim/loan.ts — banka kredisi (iflas yerine).</summary>
    public static class Loan
    {
        public static LoanState Empty() => new LoanState();
        public static double Debt(Sim sim) => Js.Max(0, (sim.State.Loan?.Principal ?? 0) + (sim.State.Loan?.Interest ?? 0));

        static double SumTo(double[] a, double lvl) { double s = 0; for (var i = 0; i < Math.Min(a.Length, (int)lvl + 1); i++) s += a[i]; return s; }

        public static double CompanyAssets(Sim sim)
        {
            var s = sim.State;
            double veh = 0; foreach (var v in s.Vehicles) veh += Balance.VEHICLE_TYPES[v.Type].Price * Balance.VEHICLE_RESALE_RATIO;
            double dep = 0; foreach (var b in sim.OwnedDepots()) dep += Balance.DEPOT.value + (SumTo(Balance.DEPOT.capacityUpgradeCost, b.CapacityLevel) + SumTo(Balance.DEPOT.dockUpgradeCost, b.DockLevel)) * 0.5;
            return veh + dep;
        }

        public static double Limit(Sim sim)
        {
            var raw = Js.Max(Balance.LOAN.minLimit, Balance.LOAN.assetRatio * CompanyAssets(sim));
            return Math.Floor(Js.Min(Balance.LOAN.maxLimit, raw) / 1000) * 1000;
        }

        public static List<double> Options(Sim sim)
        {
            if (Debt(sim) > 0) return new List<double>();
            var lim = Limit(sim);
            return Balance.LOAN.options.Select(r => Js.Max(1000, Math.Floor((lim * r) / 1000) * 1000)).Distinct().Where(x => x <= lim).ToList();
        }

        static void SetInstallment(Sim sim)
        {
            var l = sim.State.Loan;
            var debt = l.Principal + l.Interest;
            l.Installment = debt > 0 ? Math.Ceiling(debt / Balance.LOAN.installmentDays) : 0;
        }

        public static Check CanTake(Sim sim, double amount)
        {
            if (sim.State.Bankrupt) return Check.No("r.loanBankrupt");
            if (Debt(sim) > 0) return Check.No("r.loanOpen");
            if (!Options(sim).Contains(amount)) return Check.No("r.loanAmount");
            return Check.Yes();
        }

        public static Check Take(Sim sim, double amount)
        {
            var chk = CanTake(sim, amount);
            if (!chk.Ok) return chk;
            var s = sim.State;
            s.Loan.Principal = amount;
            s.Loan.Interest = s.Difficulty == "relaxed" ? 0 : Js.Round(amount * Balance.LOAN.feeRatio);
            s.Loan.Taken += 1;
            SetInstallment(sim);
            CashMove(sim, amount, "loan");
            sim.Notify("success", Msg.Of("n.loanTaken", ("amount", amount), ("n", s.Loan.Installment), ("d", Balance.LOAN.installmentDays)), "loan-take", 0);
            return Check.Yes();
        }

        static void CashMove(Sim sim, double amount, string cat)
        {
            var s = sim.State;
            s.Cash += amount;
            s.Today.ByCategory[cat] = s.Today.ByCategory.Get(cat, 0) + amount;
        }

        static double Pay(Sim sim, double payAmount)
        {
            var l = sim.State.Loan;
            var debt = l.Principal + l.Interest;
            var p = Js.Min(payAmount, debt);
            if (p <= 0) return 0;
            var intPart = Js.Round((p * l.Interest) / debt);
            var prinPart = p - intPart;
            l.Interest -= intPart;
            l.Principal -= prinPart;
            if (l.Principal + l.Interest < 1) { l.Principal = 0; l.Interest = 0; }
            if (intPart > 0) sim.Expense(intPart, "loan_interest");
            if (prinPart > 0) CashMove(sim, -prinPart, "loan_repay");
            return p;
        }

        public static Check Repay(Sim sim, bool full)
        {
            var l = sim.State.Loan;
            if (Debt(sim) <= 0) return Check.No("r.loanNone");
            if (full)
            {
                var need = Math.Ceiling(l.Principal);
                if (sim.State.Cash < need) return Check.No(Msg.Of("r.noMoney", ("amount", need)));
                CashMove(sim, -need, "loan_repay");
                l.Principal = 0; l.Interest = 0;
            }
            else
            {
                var amt = Js.Min(l.Installment, Debt(sim));
                if (sim.State.Cash < amt) return Check.No(Msg.Of("r.noMoney", ("amount", amt)));
                Pay(sim, amt);
            }
            SetInstallment(sim);
            if (Debt(sim) <= 0) sim.Notify("success", Msg.Of("n.loanPaid"), "loan-paid", 0);
            return Check.Yes();
        }

        public static void Daily(Sim sim)
        {
            var l = sim.State.Loan;
            if (Debt(sim) <= 0) return;
            Pay(sim, l.Installment);
            if (Debt(sim) <= 0) { SetInstallment(sim); sim.Notify("success", Msg.Of("n.loanPaid"), "loan-paid", 0); }
        }

        public static bool Rescue(Sim sim)
        {
            var s = sim.State;
            var deficit = Js.Max(0, -s.Cash);
            var amount = Math.Ceiling((deficit + Balance.LOAN.rescueBuffer) / 500) * 500;
            var fee = s.Difficulty == "relaxed" ? 0 : Js.Round(amount * Balance.LOAN.rescueFee);
            var cap = Limit(sim) * Balance.LOAN.hardCapMul;
            if (Debt(sim) + amount + fee > cap) return false;
            s.Loan.Principal += amount; s.Loan.Interest += fee; s.Loan.Rescues += 1; s.Loan.Taken += 1;
            SetInstallment(sim);
            CashMove(sim, amount, "loan");
            sim.Emit(new GameEvent("loan_rescue", ("amount", amount)));
            sim.Notify("warning", Msg.Of("n.loanRescue", ("amount", amount), ("fee", fee)), "loan-rescue", 0);
            return true;
        }

        static double N(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 ? v : 0;
        public static LoanState Sanitize(LoanState o)
        {
            o ??= new LoanState();
            var l = new LoanState { Principal = N(o.Principal), Interest = N(o.Interest), Installment = N(o.Installment), Taken = Math.Floor(N(o.Taken)), Rescues = Math.Floor(N(o.Rescues)) };
            var debt = l.Principal + l.Interest;
            if (debt > 0 && l.Installment <= 0) l.Installment = Math.Ceiling(debt / Balance.LOAN.installmentDays);
            if (debt <= 0) l.Installment = 0;
            return l;
        }
    }
}
