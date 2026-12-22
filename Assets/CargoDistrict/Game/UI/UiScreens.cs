using System;
using System.Collections.Generic;
using System.Linq;
using CargoDistrict.Sim;
using UnityEngine;
using UnityEngine.UI;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Game.UI
{
    /// <summary>
    /// Aşama 3b ekranları: görevler/hedefler/serbest oyun, günlük siparişler, Şehir Atölyesi (girişim + araştırma),
    /// dağıtım hatları, depo kartında hava kargo ve liman, ana menü, kayıt dışa/içe aktarma.
    /// Web karşılıkları: CompanyPanel, FreePlay, CityLab, FleetPanel (hatlar), Operations (hava), PortPanel, MainMenu, Saves.
    /// </summary>
    public partial class UiRoot
    {
        bool firstLoad = true, menuOpen, labCancelArm;
        string labPace = "relaxed";
        LineDraft draft; string editingLine;
        RectTransform menu;

        // ------------------------------------------------------------------ imzalar
        string CompanySig()
        {
            var s = Sim.State;
            return $"{s.Chapter.Claimed.Count}|{s.Chapter2?.Claimed.Count}|{s.Goals.Count}|{string.Join(",", s.Orders?.List.Select(o => o.Id + o.Claimed + Orders.Progress(Sim, o).cur) ?? new string[0])}" +
                   $"|{s.Ventures?.Active?.Path}{(s.Ventures?.Active != null ? string.Join(",", Ventures.Objectives(Sim, s.Ventures.Active.Path, s.Ventures.Active.Pace).Select(o => o.Cur)) : "")}" +
                   $"|{(s.Ventures != null ? Ventures.Points(s.Ventures) : 0)}|{labPace}{labCancelArm}|{s.FreePlay?.Claimed?.Count}";
        }

        string LinesSig() => string.Join(",", Sim.State.Lines.Select(l => l.Id + l.Status + l.Trips + l.Active + Js.Round(LineJournal.Sum(l, Sim.State.Day).Net))) + "|" + DraftSig();
        string DraftSig() => draft == null ? "-" : $"{draft.SourceId}{draft.DestId}{draft.Product}{draft.VehicleId}{draft.MaxLoad}{draft.MinLoad}{draft.TargetStock}{draft.Backhaul}{editingLine}";

        string DepotSig(Building b)
        {
            if (b.Kind != "depot") return "";
            var f = Logistics.ActiveFlight(Sim, b.Id);
            var p = Sim.State.Port;
            return $"{b.AirLink}{(f != null ? Logistics.FlightPhase(f, Sim.State.Time) : "")}{Sim.State.Logistics?.Completed}" +
                   $"{(p != null ? Port.QuayTotal(p) + "/" + p.Transfers.Count + Port.ShipPhase(Sim).phase + p.AutoSail : "noport")}";
        }

        static string Bar(double cur, double target) { var n = target <= 0 ? 10 : (int)Math.Round(10 * Math.Min(1, cur / target)); return new string('■', n) + new string('□', 10 - n); }

        // ================================================================== görevler, hedefler, serbest oyun
        void GoalsBody()
        {
            var s = Sim.State;
            var cur = Chapter.Current(Sim);
            foreach (var ch in new[] { "ch1", "ch2" })
            {
                var list = ch == "ch1" ? Chapter.CHAPTER1 : Chapter.CHAPTER2;
                var st = ch == "ch1" ? s.Chapter : s.Chapter2;
                var card = Card();
                Line(card, Loc.T(ch + ".title"), 15, K.Text, FontStyle.Bold);
                if (ch == "ch2" && !Chapter.Chapter2Open(Sim)) { Line(card, Loc.T("ch2.locked"), 13, K.Dim); continue; }
                if (st?.Completed == true) { Line(card, Loc.T("task.done"), 13, K.Ok); continue; }
                foreach (var t in list)
                {
                    var done = st != null && st.Claimed.Contains(t.Id);
                    var isCur = cur != null && cur.Id == t.Id && cur.Chapter == ch;
                    if (!done && !isCur) continue;
                    if (done) { Line(card, "✓ " + Loc.T($"{ch}.{t.Id}.title"), 13, K.Dim); continue; }
                    Line(card, "▶ " + Loc.T($"{ch}.{t.Id}.title"), 14, K.Action, FontStyle.Bold);
                    Line(card, Loc.T($"{ch}.{t.Id}.desc"), 13);
                    var pr = Chapter.Progress(Sim, t.Id);
                    if (pr.Target > 1) Line(card, $"{Bar(pr.Cur, pr.Target)}  {Js.Min(pr.Cur, pr.Target)}/{pr.Target}", 13, K.Dim);
                    Line(card, Loc.T("ch1.reward", ("amount", Loc.Num(t.Money))) + $" · {t.Xp} XP", 12, K.Ok);
                }
                var left = list.Count(t => st == null || !st.Claimed.Contains(t.Id)) - 1;
                if (left > 0) Line(card, L($"+{left} görev sırada", $"+{left} more tasks"), 12, K.Dim);
            }

            var gc2 = Card();
            Line(gc2, L("Şirket hedefleri", "Company goals"), 15, K.Text, FontStyle.Bold);
            foreach (var g in GOALS)
            {
                var done = s.Goals.Get(g.Id, false);
                var (c, tg) = Goals.Progress(Sim, g);
                Line(gc2, (done ? "✓ " : "• ") + Loc.T("goal." + g.Id) + (done ? "" : $"  ({Js.Round(Js.Min(c, tg))}/{Js.Round(tg)})"), 13, done ? K.Dim : K.Text);
                if (!done && Goals.Current(Sim)?.Id == g.Id)
                {
                    Line(gc2, Loc.T("goal." + g.Id + ".hint"), 12, K.Dim);
                    Line(gc2, $"{Loc.Money(g.Reward)} · {g.Xp} XP", 12, K.Ok);
                }
            }

            var fp = Card();
            Line(fp, Loc.T("free.title"), 15, K.Text, FontStyle.Bold);
            if (!FreePlay.Open(Sim)) { Line(fp, Loc.T("free.locked"), 13, K.Dim); return; }
            Line(fp, Loc.T("free.intro"), 12, K.Dim);
            foreach (var t in FreePlay.FREEPLAY)
            {
                var (val, eligible, _) = FreePlay.TrackValue(Sim, t.Id);
                var next = FreePlay.NextTier(Sim, t.Id);
                var unit = t.Unit == "%" ? "%" : "";
                Line(fp, Loc.T($"free.{t.Id}.title") + " · " + Loc.T("free.tier", ("n", FreePlay.ClaimedTiers(Sim, t.Id)), ("total", t.Tiers.Length)), 14, K.Text, FontStyle.Bold);
                if (next != null) Line(fp, $"{Bar(val, next.Value.tier.Target)}  {Js.Round(val)}{unit}/{next.Value.tier.Target}{unit} · {Loc.Money(next.Value.tier.Money)}", 12, eligible ? K.Dim : K.Warn);
                else Line(fp, Loc.T("task.done"), 12, K.Ok);
            }
        }

        // ================================================================== günlük siparişler
        void OrdersBody()
        {
            var o = Sim.State.Orders;
            var head = Card();
            Line(head, Loc.T("orders.title"), 15, K.Text, FontStyle.Bold);
            Line(head, Loc.T("orders.streak", ("n", Orders.CurrentStreak(Sim))), 13, K.Dim);
            if (o == null || o.List.Count == 0) { Line(head, Loc.T("orders.resetHint"), 13, K.Dim); return; }
            foreach (var ord in o.List)
            {
                var card = Card(); var id = ord.Id;
                var (cur, target, done) = Orders.Progress(Sim, ord);
                var amt = ord.Kind == "sales" ? Loc.Money(target) : Loc.Num(target);
                Line(card, Loc.T("orders.kind." + ord.Kind, ("n", amt)), 14, K.Text, FontStyle.Bold);
                Line(card, $"{Bar(cur, target)}  {(ord.Kind == "sales" ? Loc.Money(Js.Min(cur, target)) : Loc.Num(Js.Min(cur, target)))} / {amt}", 13, K.Dim);
                Line(card, Loc.T("orders.reward", ("amount", Loc.Money(ord.Money)), ("xp", ord.Xp)), 12, K.Ok);
                if (ord.Claimed) Line(card, Loc.T("orders.claimed"), 13, K.Dim);
                else
                {
                    var b = K.Button(card, done ? Loc.T("orders.claim") : Loc.T("orders.inProgress"), () => Result(Orders.Claim(Sim, id)));
                    b.interactable = Orders.CanClaim(Sim, id).Ok;
                }
            }
            Line(sheetContent, o.BonusClaimed ? Loc.T("orders.allDone") : Loc.T("orders.bonusHint", ("amount", Loc.Money(Orders.StreakBonus(Orders.CurrentStreak(Sim) + 1))), ("n", Orders.CurrentStreak(Sim) + 1)), 12, K.Dim);
            Line(sheetContent, Loc.T("orders.resetHint"), 12, K.Dim);
        }

        // ================================================================== Şehir Atölyesi
        void LabBody()
        {
            var s = Sim.State; var v = s.Ventures;
            if (v == null) { Line(sheetContent, Loc.T("lab.intro"), 13, K.Dim); return; }
            var head = Card();
            Line(head, Loc.T("lab.title"), 15, K.Text, FontStyle.Bold);
            Line(head, $"{Ventures.Completed(v)} {Loc.T("lab.projectsDone")} · {Loc.T("lab.points", ("n", Ventures.Points(v)))}", 13, K.Dim);
            var adv = Ventures.CityAdvice(Sim);
            if (adv != null && Loc.Has("lab.advice." + adv)) Line(head, Loc.T("lab.advisor") + ": " + Loc.T("lab.advice." + adv), 12, K.Action);

            var a = v.Active;
            if (a != null)
            {
                var card = Card();
                Line(card, Loc.T("lab.active"), 12, K.Dim, FontStyle.Bold);
                Line(card, Loc.T("lab.path." + a.Path) + " · " + Loc.T("lab.stage", ("n", v.Ranks[a.Path] + 1)) + " · " + Loc.T("lab." + a.Pace), 14, K.Text, FontStyle.Bold);
                var objs = Ventures.Objectives(Sim, a.Path, a.Pace);
                foreach (var ob in objs) Line(card, $"{Loc.T("lab.obj." + ob.Id)}: {Js.Min(ob.Cur, ob.Target)}/{ob.Target}  {Bar(ob.Cur, ob.Target)}", 13);
                Line(card, Loc.T("lab.reward", ("cash", Loc.Money(Ventures.Reward(v.Ranks[a.Path], a.Pace)))), 12, K.Ok);
                var claim = K.Button(card, Loc.T("lab.claim"), () => { if (Ventures.Claim(Sim)) { gc.Touched(); ShowToast(Loc.T("lab.claimed"), "success"); RebuildPanel(); } });
                claim.interactable = objs.All(o => o.Cur >= o.Target);
                if (!labCancelArm) K.Button(card, Loc.T("lab.switch"), () => { labCancelArm = true; RebuildPanel(); }, K.PanelHi, K.Text);
                else
                {
                    Line(card, Loc.T("lab.cancelNote"), 12, K.Warn);
                    var row = K.Row(card.transform);
                    K.Button(row.transform, Loc.T("lab.confirmCancel"), () => { v.Active = null; labCancelArm = false; gc.Touched(); ShowToast(Loc.T("lab.cancelled"), "info"); RebuildPanel(); }, K.Danger, K.ActionText);
                    K.Button(row.transform, Loc.T("common.cancel"), () => { labCancelArm = false; RebuildPanel(); }, K.PanelHi, K.Text);
                }
            }
            else
            {
                Line(sheetContent, Loc.T("lab.choose"), 14, K.Text, FontStyle.Bold);
                Line(sheetContent, Loc.T("lab.paceNote"), 12, K.Dim);
                var pr = K.Row(sheetContent);
                foreach (var p in new[] { "relaxed", "standard" })
                {
                    var pp = p; var on = labPace == p;
                    K.Button(pr.transform, Loc.T("lab." + p), () => { labPace = pp; RebuildPanel(); }, on ? K.Action : K.PanelHi, on ? K.ActionText : K.Text);
                }
                foreach (var path in Ventures.PATHS)
                {
                    var card = Card(); var pth = path; var lk = Ventures.Lock(Sim, path);
                    Line(card, Loc.T("lab.path." + path) + $" · {v.Ranks[path]}/8 {Loc.T("lab.stages")}", 14, K.Text, FontStyle.Bold);
                    Line(card, Loc.T("lab.desc." + path), 12, K.Dim);
                    if (v.Ranks[path] < 8)
                    {
                        Line(card, string.Join(" · ", Ventures.Objectives(Sim, path, labPace).Select(o => $"{Loc.T("lab.obj." + o.Id)}: {o.Target}")), 12);
                        Line(card, Loc.T("lab.reward", ("cash", Loc.Money(Ventures.Reward(v.Ranks[path], labPace)))), 12, K.Ok);
                    }
                    var b = K.Button(card, Loc.T(lk ?? "lab.start"), () => { if (Ventures.Start(Sim, pth, labPace)) { gc.Touched(); ShowToast(Loc.T("lab.started"), "success"); RebuildPanel(); } });
                    b.interactable = lk == null;
                }
            }

            var rc = Card();
            Line(rc, Loc.T("lab.research") + " · " + Loc.T("lab.points", ("n", Ventures.Points(v))), 15, K.Text, FontStyle.Bold);
            Line(rc, Loc.T("lab.researchNote"), 12, K.Dim);
            foreach (var k in Ventures.TECHS)
            {
                var kk = k; var n = v.Research[k]; var step = k == "handling" ? 10 : 5;
                var cost = Ventures.ResearchCost(v, k); var why = Ventures.ResearchReason(Sim, k);
                Line(rc, $"{Loc.T("lab.tech." + k)} · {n}/3", 14, K.Text, FontStyle.Bold);
                Line(rc, Loc.T("lab.effect." + k, ("n", n * step)) + (n < 3 ? " · " + Loc.T("lab.nextEffect", ("n", (n + 1) * step)) + " · " + Loc.T("lab.cost", ("n", cost.points), ("cash", Loc.Money(cost.cash))) : ""), 12, K.Dim);
                var b = K.Button(rc, Loc.T(why ?? "lab.researchAction"), () => { if (Ventures.BuyResearch(Sim, kk)) { gc.Touched(); ShowToast(Loc.T("lab.researched"), "success"); RebuildPanel(); } }, K.PanelHi, K.Text);
                b.interactable = why == null;
            }
        }

        // ================================================================== dağıtım hatları
        void LinesBody()
        {
            var s = Sim.State;
            Line(sheetContent, Loc.T("lines.intro"), 12, K.Dim);
            foreach (var l in s.Lines.OrderBy(x => x.Num))
            {
                var card = Card(); var id = l.Id;
                var lh = K.Row(card, 6); lh.childForceExpandWidth = false;
                K.Item(lh.transform, l.Product, 22);
                Line(lh.transform, $"{Loc.T("lines.name", ("n", l.Num))} · {Product(l.Product)}", 15, K.Text, FontStyle.Bold).Size(flexW: 1);
                Line(card, $"{BName(l.SourceId)} → {BName(l.DestId)}", 13, K.Dim);
                var veh = Sim.Vehicle(l.VehicleId);
                Line(card, (veh != null ? Loc.M(Fleet.VehicleName(veh)) : Loc.T("lines.noVehicle")) + " · " + (Loc.Has("lines.st." + l.Status) ? Loc.T("lines.st." + l.Status) : l.Status), 13, l.Status == "running" ? K.Ok : K.Warn);
                Line(card, Loc.T("lines.stats", ("trips", l.Trips), ("moved", l.Moved)), 12, K.Dim);
                var week = LineJournal.Sum(l, s.Day); var log = (l.Journal ?? new List<LineDay>()).Where(x => x.Day > s.Day - 7 && x.Day <= s.Day).ToList();
                double secs = log.Sum(x => x.ActiveSeconds ?? 0), inc = log.Sum(x => x.Income);
                Line(card, $"{Loc.T("terminal.FleetPanel15")} {Loc.Signed(week.Net)}", 13, week.Net >= 0 ? K.Ok : K.Warn, FontStyle.Bold);
                Line(card, $"{week.Trips} {Loc.T("terminal.FleetPanel16")} · {week.Idle} {Loc.T("terminal.FleetPanel17")}" + (secs > 0 ? $" · {Loc.Pct(week.Idle / secs)}" : "") + $" · {Loc.T("terminal.revenues")} {Loc.Money(inc)} · {Loc.T("terminal.outlay")} {Loc.Money(inc - week.Net)}", 12, K.Dim);
                var hint = l.Status == "waitingStock" ? "terminal.FleetPanel11" : l.Status == "destFull" ? "terminal.FleetPanel12" : l.Status == "noRoute" ? "terminal.FleetPanel13" : week.Net < 0 && week.Trips > 0 ? "terminal.FleetPanel14" : null;
                if (hint != null) Line(card, Loc.T(hint), 12, K.Warn);
                if (l.Backhaul == true && (l.BackTrips ?? 0) > 0) Line(card, Loc.T("lines.backStats", ("trips", l.BackTrips ?? 0), ("n", l.BackUnits ?? 0), ("income", Loc.Money(l.BackIncome ?? 0))), 12, K.Dim);
                var row = K.Row(card.transform);
                K.Button(row.transform, l.Active ? Loc.T("lines.pause") : Loc.T("lines.run"), () => { Lines.SetActive(Sim, id, !l.Active); gc.Touched(); panelSig = null; }, K.PanelHi, K.Text, 13);
                K.Button(row.transform, Loc.T("lines.edit"), () =>
                {
                    editingLine = id;
                    draft = new LineDraft { SourceId = l.SourceId, DestId = l.DestId, Product = l.Product, VehicleId = l.VehicleId, MaxLoad = l.MaxLoad, MinLoad = l.MinLoad, TargetStock = l.TargetStock, Backhaul = l.Backhaul };
                    RebuildPanel();
                }, K.PanelHi, K.Text, 13);
                K.Button(row.transform, Loc.T("lines.delete"), () => { Lines.Delete(Sim, id); gc.Touched(); if (editingLine == id) { editingLine = null; draft = null; } panelSig = null; }, K.PanelHi, K.Warn, 13);
            }

            if (draft == null)
            {
                if (Lines.Products(Sim).Count == 0) { Line(sheetContent, Loc.T("lines.needDest"), 13, K.Warn); return; }
                K.Button(sheetContent, Loc.T("lines.new"), () => { editingLine = null; draft = Lines.Defaults(Sim, null); RebuildPanel(); });
                return;
            }
            LineForm();
        }

        void LineForm()
        {
            var d = draft;
            var card = K.Card(sheetContent, K.Panel);
            Line(card, editingLine != null ? Loc.T("lines.editTitle") : Loc.T("lines.newTitle"), 15, K.Text, FontStyle.Bold);
            var products = Lines.Products(Sim);
            if (products.Count == 0) { Line(card, Loc.T("lines.needDest"), 13, K.Warn); }
            Cycle(card, Loc.T("lines.product"), Product(d.Product), products, d.Product, p =>
            {
                d.Product = p;
                var dests = Lines.Dests(Sim, p); if (!dests.Any(x => x.Id == d.DestId)) d.DestId = dests.FirstOrDefault()?.Id ?? "";
                var srcs = Lines.Sources(Sim, p).Where(x => x.Id != d.DestId).ToList(); if (!srcs.Any(x => x.Id == d.SourceId)) d.SourceId = srcs.FirstOrDefault()?.Id ?? "";
            });
            Cycle(card, Loc.T("lines.source"), BName(d.SourceId), Lines.Sources(Sim, d.Product).Where(x => x.Id != d.DestId).Select(x => x.Id).ToList(), d.SourceId, x => d.SourceId = x);
            Cycle(card, Loc.T("lines.dest"), BName(d.DestId), Lines.Dests(Sim, d.Product).Where(x => x.Id != d.SourceId).Select(x => x.Id).ToList(), d.DestId, x => d.DestId = x);
            var vehicles = new List<string> { "" };
            vehicles.AddRange(Sim.State.Vehicles.Where(v => string.IsNullOrEmpty(v.LineId) || v.LineId == editingLine).Select(v => v.Id));
            var cv = Sim.Vehicle(d.VehicleId);
            Cycle(card, Loc.T("lines.vehicle"), cv != null ? Loc.M(Fleet.VehicleName(cv)) : Loc.T("lines.noVehicle"), vehicles, d.VehicleId ?? "", x =>
            {
                d.VehicleId = x == "" ? null : x;
                var v = Sim.Vehicle(d.VehicleId);
                if (v != null) { var cap = VEHICLE_TYPES[v.Type].Capacity; d.MaxLoad = Js.Min(d.MaxLoad, cap); if (d.MaxLoad < 1) d.MaxLoad = cap; d.MinLoad = Js.Min(d.MinLoad, d.MaxLoad); }
            });
            var maxCap = cv != null ? VEHICLE_TYPES[cv.Type].Capacity : 40;
            Stepper(card, Loc.T("lines.maxLoad"), d.MaxLoad, 1, maxCap, 1, x => { d.MaxLoad = x; if (d.MinLoad > x) d.MinLoad = x; });
            Stepper(card, Loc.T("lines.minLoad"), d.MinLoad, 1, d.MaxLoad, 1, x => d.MinLoad = x);
            var dst = Sim.Building(d.DestId);
            Stepper(card, Loc.T("lines.target"), d.TargetStock, 5, dst != null ? Lines.DestCap(dst, d.Product) : 100, 5, x => d.TargetStock = x);
            var bh = d.Backhaul == true;
            K.Button(card, Loc.T("lines.backhaul") + (bh ? " · " + L("Açık", "On") : " · " + L("Kapalı", "Off")), () => { d.Backhaul = !bh; RebuildPanel(); }, K.PanelHi, K.Text, 13);

            var plan = Lines.Plan(Sim, d.SourceId, d.DestId, d.Product, d.VehicleId);
            if (plan.Reason == null && plan.Tiles > 0)
                Line(card, L($"{plan.Tiles} hücre · günde ≈{Js.Round(plan.TripsDay)} sefer · ≈{Js.Round(plan.UnitsDay)} birim", $"{plan.Tiles} tiles · ≈{Js.Round(plan.TripsDay)} trips/day · ≈{Js.Round(plan.UnitsDay)} units/day"), 12, K.Dim);
            Line(card, Loc.T("lines.econNote"), 12, K.Dim);
            var chk = Lines.Validate(Sim, d, editingLine);
            if (!chk.Ok) Line(card, Loc.M(chk.Reason), 12, K.Warn);
            var row = K.Row(card.transform);
            K.Button(row.transform, Loc.T("common.cancel"), () => { draft = null; editingLine = null; RebuildPanel(); }, K.PanelHi, K.Text);
            var save = K.Button(row.transform, Loc.T("lines.save"), () =>
            {
                var r = editingLine != null ? Lines.Update(Sim, editingLine, d) : Lines.Create(Sim, d);
                Result(r);
                if (r.Ok) { draft = null; editingLine = null; RebuildPanel(); }
            });
            save.interactable = chk.Ok;
        }

        void Cycle(Transform parent, string label, string value, List<string> options, string cur, Action<string> set)
        {
            var row = K.Row(parent);
            var t = K.Label(row.transform, $"{label}: {value}", 13); t.Size(flexW: 1);
            var b = K.Button(row.transform, "›", () =>
            {
                if (options.Count == 0) return;
                var i = options.IndexOf(cur);
                set(options[(i + 1) % options.Count]); RebuildPanel();
            }, K.PanelHi, K.Text, 18);
            b.Size(prefW: 52); b.interactable = options.Count > 1 || (options.Count == 1 && options[0] != cur);
        }

        void Stepper(Transform parent, string label, double val, double min, double max, double step, Action<double> set)
        {
            var row = K.Row(parent);
            var t = K.Label(row.transform, $"{label}: {val}", 13); t.Size(flexW: 1);
            var m = K.Button(row.transform, "−", () => { set(Math.Max(min, val - step)); RebuildPanel(); }, K.PanelHi, K.Text, 18); m.Size(prefW: 48); m.interactable = val > min;
            var p = K.Button(row.transform, "+", () => { set(Math.Min(max, val + step)); RebuildPanel(); }, K.PanelHi, K.Text, 18); p.Size(prefW: 48); p.interactable = val < max;
        }

        // ================================================================== depo: hava kargo ve liman
        void DepotLogistics(Transform main, Building b)
        {
            var id = b.Id; var s = Sim.State;
            // hava kargo
            if (b.AirLink != true)
            {
                if (Sim.Level >= 2)
                {
                    var why = Logistics.AirLinkReason(Sim, b);
                    var btn = K.Button(main, $"{Loc.T("ops.openLink")} · {Loc.Money(Logistics.AIR_LINK_COST)}", () => { if (Logistics.OpenAirLink(Sim, id)) { gc.Touched(); panelSig = null; } }, K.PanelHi, K.Text);
                    btn.interactable = why == null;
                    if (why != null) Line(main, Loc.T(why), 12, K.Warn);
                }
            }
            else
            {
                Line(main, Loc.T("ops.air") + $" · {Loc.T("ops.completed")}: {s.Logistics?.Completed ?? 0}", 13, K.Action, FontStyle.Bold);
                var f = Logistics.ActiveFlight(Sim, id);
                if (f != null) Line(main, $"{Product(f.Product)} {f.Amount} · {Loc.T("ops.phase." + Logistics.FlightPhase(f, s.Time))}", 13);
                else
                {
                    var prods = b.Stock.Where(kv => Sim.Available(b, kv.Key) >= Logistics.AIR_QTY).Select(kv => kv.Key).Take(3).ToList();
                    if (prods.Count == 0) Line(main, Loc.T("ops.noStock"), 12, K.Dim);
                    foreach (var p in prods)
                    {
                        var pp = p; var why = Logistics.DispatchReason(Sim, b, p);
                        var btn = K.Button(main, $"{Loc.T("ops.dispatch")}: {Product(p)} {Logistics.AIR_QTY} · −{Loc.Money(Logistics.AIR_FEE)} → +{Loc.Money(Logistics.AirRevenue(p))}",
                            () => { if (Logistics.DispatchAir(Sim, id, pp)) { gc.Touched(); panelSig = null; } }, K.PanelHi, K.Text, 13);
                        btn.interactable = why == null;
                    }
                }
            }

            // liman (yalnız kıyı şehri)
            if (!s.Chapter.Flags.Contains("coast324")) return;
            var port = s.Port;
            if (port == null)
            {
                if (Sim.Level < Port.PORT_LEVEL) return;
                var why = Port.OpenReason(Sim, b);
                Line(main, Loc.T("port.title"), 13, K.Action, FontStyle.Bold);
                var btn = K.Button(main, $"{Loc.T("port.open")} · {Loc.Money(Port.PORT_OPEN_COST)}", () => { if (Port.Open(Sim, id)) { gc.Touched(); panelSig = null; } }, K.PanelHi, K.Text);
                btn.interactable = why == null;
                if (why != null) Line(main, Loc.T(why), 12, K.Warn);
                return;
            }
            if (port.DepotId != id) { Line(main, Loc.T("port.otherDepot", ("name", BName(port.DepotId))), 12, K.Dim); return; }
            Line(main, Loc.T("port.title") + " · " + Loc.T("port.phase." + Port.ShipPhase(Sim).phase), 13, K.Action, FontStyle.Bold);
            var quay = string.Join(", ", port.Quay.Where(kv => kv.Value > 0).Select(kv => $"{Product(kv.Key)} {Js.Round(kv.Value)}"));
            Line(main, $"{Loc.T("port.step.quay")}: {(quay.Length > 0 ? quay : "—")} · {Port.QuayTotal(port)}/{Port.QUAY_CAP}" + (port.Transfers.Count > 0 ? $" · +{Port.InTransfer(port)}" : ""), 12);
            Line(main, $"{Loc.T("port.voyages")}: {port.Voyages} · {Loc.T("port.revenue")}: {Loc.Money(port.Revenue)}", 12, K.Dim);
            foreach (var p in b.Stock.Where(kv => Sim.Available(b, kv.Key) >= Port.STAGE_QTY).Select(kv => kv.Key).Take(3).ToList())
            {
                var pp = p; var why = Port.StageReason(Sim, p);
                var btn = K.Button(main, Product(p) + " · " + Loc.T("port.stage", ("n", Port.STAGE_QTY), ("s", Port.TransferDuration(b))), () => { if (Port.StageToQuay(Sim, pp)) { gc.Touched(); panelSig = null; } }, K.PanelHi, K.Text, 13);
                btn.interactable = why == null;
            }
            var sw = Port.SailReason(Sim);
            var sail = K.Button(main, $"{Loc.T("port.sail")} · −{Loc.Money(Port.SHIP_FEE)}", () => { if (Port.Sail(Sim)) { gc.Touched(); panelSig = null; } }, K.PanelHi, K.Text, 13);
            sail.interactable = sw == null;
            if (sw != null) Line(main, Loc.T(sw, ("n", Port.SHIP_MIN)), 12, K.Dim);
            K.Button(main, Loc.T("port.auto", ("n", Port.SHIP_MIN)) + (port.AutoSail ? " · " + L("Açık", "On") : " · " + L("Kapalı", "Off")), () => { port.AutoSail = !port.AutoSail; gc.Touched(); panelSig = null; }, K.PanelHi, K.Text, 12);
        }

        // ================================================================== yeni şehir seçenekleri
        static readonly (string mode, string tr, string en)[] NewGameModes =
        {
            ("meadow", "Boş kıyı (önerilen)", "Open coast (recommended)"), ("founding", "Kuruluş", "Founding"), ("classic", "Klasik şehir", "Classic city"), ("small", "Küçük başlangıç", "Small start"),
        };
        bool relaxedNew;
        void RelaxToggle(Transform parent)
        {
            K.Button(parent, Loc.T("terminal.MainMenu26") + (relaxedNew ? " · " + L("Açık", "On") : " · " + L("Kapalı", "Off")), () => { relaxedNew = !relaxedNew; if (menuOpen) ShowMainMenu(); else RebuildPanel(); }, K.PanelHi, relaxedNew ? K.Action : K.Text, 13);
            if (relaxedNew) K.Label(parent, Loc.T("terminal.MainMenu27"), 12, K.Dim, TextAnchor.MiddleCenter);
        }
        /// <summary>Boş kıyı her zaman aynı haritadır (web ile aynı tohum), çünkü sahnede düzenlenen çevre bu haritaya aittir.</summary>
        bool StartNew(string mode)
        {
            if (!ShelveCurrent()) return false;
            gc.NewGame(mode, mode == "meadow" ? DEFAULT_SEED : (double)DateTime.UtcNow.Ticks % 1000000, relaxedNew); return true;
        }

        // ================================================================== giriş ekranı (web MainMenu.tsx + coast.css .terminal.night)
        string menuPanel; // null | cities | settings | store | privacy | help
        RectTransform cardHost;
        bool Started => Founding.Phase(Sim) != "depot"; // deposu bile kurulmamış şehir saklanmaya değmez
        bool HasCity => gc.LoadedExisting || Started;

        void ShowMainMenu()
        {
            menuOpen = true; gc.PauseReasons.Add("menu"); FitScale();
            var scroll = 0f; if (menu) { var old = menu.GetComponentInChildren<ScrollRect>(); if (old) scroll = old.content.anchoredPosition.y; menu.gameObject.SetActive(false); Destroy(menu.gameObject); }
            var bg = K.Box("MainMenu", canvas.transform, Mats.Hex(0x07131E)); menu = bg.rectTransform.Anchor(Vector2.zero, Vector2.one); menu.SetSiblingIndex(safe.GetSiblingIndex() + 1);

            // liman görseli: ekranı kaplar, oranı bozulmaz
            var tex = Resources.Load<Texture2D>("Art/harbor");
            if (tex)
            {
                var im = K.Rect("Liman", menu).gameObject.AddComponent<RawImage>(); im.texture = tex; im.raycastTarget = false;
                var fit = im.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectRatio = (float)tex.width / tex.height; fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            }
            var night = Mats.Hex(0x03101C);
            K.Fade(menu, night, false, (0, 0.93f), (0.23f, 0.81f), (0.58f, 0.2f), (0.9f, 0), (1, 0));
            K.Fade(menu, night, true, (0, 0.62f), (0.3f, 0), (1, 0));

            // yazı ve düğmeler çentiğin dışında kalır, görsel bütün ekranı kaplar
            menuSafe = K.Rect("Güvenli alan", menu).Anchor(Vector2.zero, Vector2.one); ApplySafeArea(); var phone = Phone.On;
            var col = K.Rect("Sol", menuSafe).Anchor(Vector2.zero, new Vector2(0, 1), new Vector2(phone ? 32 : 104, 0), new Vector2(phone ? 372 : 384, 0));
            var v = K.VList(col, phone ? 4 : 7, 0); v.childAlignment = TextAnchor.MiddleLeft;

            // marka satırı
            var kick = K.Rect("Marka", col); kick.Size(minH: 26);
            K.IconAt(kick, "ui_Brand", 46, Mats.Hex(0x73E4D4), new Vector2(0, 0.5f), new Vector2(23, 0));
            var kt = K.Ui(kick, Loc.T("terminal.MainMenu25"), 9, Mats.Hex(0x9FEBE2)); kt.horizontalOverflow = HorizontalWrapMode.Overflow; kt.gameObject.AddComponent<Tracking>().Em = 0.16f;
            kt.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(55, 0), Vector2.zero);
            K.Gap(col, 2);
            if (phone)
            {
                var t = K.Ui(col, "CARGO <color=#AFE3DF>DISTRICT</color>", 46, Color.white, TextAnchor.MiddleLeft, K.UiBlack); t.supportRichText = true; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.Size(minH: 44); t.GetComponent<LayoutElement>().preferredHeight = 44;
            }
            else foreach (var (word, color) in new[] { ("CARGO", Color.white), ("DISTRICT", Mats.Hex(0xAFE3DF)) })
            {
                var t = K.Ui(col, word, 65, color, TextAnchor.MiddleLeft, K.UiBlack); t.horizontalOverflow = HorizontalWrapMode.Overflow; t.Size(minH: 50); t.GetComponent<LayoutElement>().preferredHeight = 50;
                t.gameObject.AddComponent<Tracking>().Em = -0.065f;
            }
            K.Ui(col, Loc.T("menu.tagline"), 13, Mats.Hex(0xDAE5ED)).Size(minH: phone ? 24 : 34);
            if (!phone) K.Gap(col, 10);

            if (HasCity)
                K.MenuButton(col, "ui_Play", Loc.T("menu.continue"), Loc.T("hud.day", ("day", Sim.State.Day)) + " · " + Loc.Money(Sim.State.Cash) + " · " + Loc.T("hud.level", ("level", Sim.Level)), CloseMenu, true);
            K.MenuButton(col, "ui_Building2", Loc.T("menu.new"), null, () => { if (StartNew("meadow")) CloseMenu(); }, !HasCity);

            // rahat mod kutusu
            var rb = K.Button(col, Loc.T("terminal.MainMenu26"), () => { relaxedNew = !relaxedNew; ShowMainMenu(); }, Color.clear, Mats.Hex(0xE3F3FA), 11); var rbH = phone ? 40 : 30; rb.Size(minH: rbH); rb.GetComponent<LayoutElement>().preferredHeight = rbH;
            var rt = rb.GetComponentInChildren<Text>(); rt.font = K.UiFont; rt.alignment = TextAnchor.MiddleLeft; rt.rectTransform.offsetMin = new Vector2(24, 0);
            var boxI = K.Box("Kutu", rb.transform, relaxedNew ? Mats.Hex(0x74E7CE) : Color.white).Round(3); boxI.rectTransform.Anchor(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, -8), new Vector2(16, 8));
            if (relaxedNew)
            {
                K.IconAt(boxI.transform, "ui_Check", 13, Mats.Hex(0x072928), new Vector2(0.5f, 0.5f), Vector2.zero);
                var note = K.Rect("Not", col); K.VList(note, 0, 7);
                var nb = K.Box("Zemin", note, new Color(9 / 255f, 34 / 255f, 54 / 255f, 0.85f)).Round(5); nb.rectTransform.Anchor(Vector2.zero, Vector2.one); nb.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                K.Ui(note, Loc.T("terminal.MainMenu27"), 11, Mats.Hex(0xE3F3FA));
            }

            void Open(string p) { menuPanel = menuPanel == p ? null : p; ShowMainMenu(); }
            Transform pair = col; if (phone) { var pr = K.Row(col, 7); pair = pr.transform; } // dar ekranda ikisi yan yana
            K.MenuButton(pair, "ui_FileText", Loc.T("menu.cities"), null, () => Open("cities"), false, menuPanel == "cities");
            K.MenuButton(pair, "ui_Settings", Loc.T("menu.settings"), null, () => Open("settings"), false, menuPanel == "settings");
            if (!phone) K.Gap(col, 12);

            // alt satır: ses · dil · mağaza · gizlilik
            var foot = K.Rect("Alt", col); foot.Size(minH: phone ? 44 : 36); var x = 0f; var fw = phone ? 46 : 36;
            void Foot(string icon, UnityEngine.Events.UnityAction a)
            {
                var b = K.Button(foot, "", a, Color.clear, K.ChromeText); ((RectTransform)b.transform).Anchor(Vector2.zero, new Vector2(0, 1), new Vector2(x, 0), new Vector2(x + fw, 0));
                K.IconAt(b.transform, icon, phone ? 20 : 17, K.ChromeText, new Vector2(0.5f, 0.5f), Vector2.zero); x += fw + 4;
            }
            Foot(Audio.Sfx.Muted ? "ui_VolumeX" : "ui_Volume2", () => { Audio.Sfx.SetMuted(!Audio.Sfx.Muted); ShowMainMenu(); });
            K.Box("Ayraç", foot, new Color(190 / 255f, 215 / 255f, 240 / 255f, 0.3f)).rectTransform.Anchor(new Vector2(0, 0.2f), new Vector2(0, 0.8f), new Vector2(x, 0), new Vector2(x + 1, 0)); x += 8;
            var lang = K.Button(foot, Loc.Lang == "tr" ? "Türkçe" : "English", () => Loc.SetLang(Loc.Lang == "tr" ? "en" : "tr"), Color.clear, K.ChromeText, 12);
            ((RectTransform)lang.transform).Anchor(Vector2.zero, new Vector2(0, 1), new Vector2(x, 0), new Vector2(x + 104, 0)); lang.GetComponentInChildren<Text>().font = K.UiFont;
            K.IconAt(lang.transform, "ui_Languages", 15, K.ChromeText, new Vector2(0, 0.5f), new Vector2(14, 0)); K.IconAt(lang.transform, "ui_ChevronDown", 12, K.ChromeText, new Vector2(1, 0.5f), new Vector2(-12, 0)); x += 108;
            Foot("ui_ShoppingBag", () => Open("store")); Foot("ui_ShieldCheck", () => Open("privacy"));

            if (menuPanel == null)
            {
                var hb = K.Button(menuSafe, "? · " + Loc.T("bay.help"), () => Open("help"), new Color(0x0b / 255f, 0x20 / 255f, 0x32 / 255f, 0.87f), K.ChromeText, 13); hb.GetComponent<Image>().Round(7.5f); hb.GetComponentInChildren<Text>().font = K.UiFont;
                ((RectTransform)hb.transform).Anchor(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-181, 14), new Vector2(-15, 58)); K.Ring(hb.transform, 7.5f, new Color(0xb5 / 255f, 0xd9 / 255f, 0xee / 255f, 0.26f));
            }
            else MenuSide(scroll);
        }

        /// <summary>Giriş ekranının sağ paneli.</summary>
        void MenuSide(float scroll)
        {
            var side = K.Box("Panel", menuSafe, K.SheetBg).Round(14).rectTransform.Anchor(new Vector2(1, 0), Vector2.one, new Vector2(-560, 28), new Vector2(-28, -28));
            if (Phone.On) side.Anchor(Vector2.zero, Vector2.one, new Vector2(388, 10), new Vector2(-10, -10));
            var hb = K.Box("Başlık", side, K.ChromeHead).Round(14).rectTransform.Anchor(new Vector2(0, 1), Vector2.one, new Vector2(0, -52), Vector2.zero);
            K.Box("Alt", hb, K.ChromeHead).rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 16));
            var title = Loc.T(menuPanel switch { "cities" => "slots.title", "settings" => "menu.settings", "store" => "menu.store", "privacy" => "privacy.title", _ => "bay.help" });
            K.Ui(hb, title, 20, Mats.Hex(0xFFF5DC), TextAnchor.MiddleLeft, K.Serif).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(18, 0), new Vector2(-54, 0));
            var closeB = K.Button(hb, "", () => { menuPanel = null; ShowMainMenu(); }, Color.clear, K.ChromeText); ((RectTransform)closeB.transform).Anchor(new Vector2(1, 0), Vector2.one, new Vector2(-52, 4), new Vector2(-4, -4));
            K.IconAt(closeB.transform, "ui_X", 20, Mats.Hex(0xFFF5DC), new Vector2(0.5f, 0.5f), Vector2.zero);
            var body = K.Rect("Body", side).Anchor(Vector2.zero, Vector2.one, new Vector2(6, 8), new Vector2(-6, -56));
            var content = K.Scroll(body, out _); cardHost = content;
            try
            {
                switch (menuPanel)
                {
                    case "cities": CitiesBody(content); break;
                    case "settings": SettingsCards(); break;
                    case "store": StoreCard(); break;
                    case "privacy":
                        var pc = Card(); Line(pc, Loc.T("privacy.dataTitle"), 15, K.Text, FontStyle.Bold); Line(pc, Loc.T("privacy.local"), 14); Line(pc, Loc.T("privacy.noPerms"), 14); break;
                    default:
                        foreach (var (h, t, n) in new[] { ("bay.depot", "bay.one", 1), ("bay.road", "bay.two", 2), ("bay.dispatch", "bay.three", 3) }) { var c = Card(); Line(c, n + " · " + Loc.T(h), 16, K.Text, FontStyle.Bold); Line(c, Loc.T(t), 14); }
                        break;
                }
            }
            finally { cardHost = null; }
            content.anchoredPosition = new Vector2(0, scroll);
        }

        readonly Dictionary<string, string> cityInfo = new Dictionary<string, string>();

        /// <summary>Kayıtlı şehirler: açık şehir, rafa kaldırılanlar, dosyadan aktarma.</summary>
        void CitiesBody(RectTransform content)
        {
            var any = false;
            if (HasCity)
            {
                any = true; var c = Card(); Line(c, Loc.T("slots.active"), 12, K.Ok, FontStyle.Bold);
                Line(c, Loc.T("hud.day", ("day", Sim.State.Day)) + " · " + Loc.Money(Sim.State.Cash) + " · " + Loc.T("hud.level", ("level", Sim.Level)), 16, K.Text, FontStyle.Bold);
                K.Button(c, Loc.T("menu.continue"), CloseMenu);
            }
            foreach (var path in SaveStore.Cities())
            {
                var p = path; any = true;
                if (!cityInfo.TryGetValue(p, out var info))
                {
                    var r = Save.Deserialize(SaveStore.ReadRaw(p));
                    cityInfo[p] = info = r.Ok ? Loc.T("hud.day", ("day", r.Sim.State.Day)) + " · " + Loc.Money(r.Sim.State.Cash) + " · " + Loc.T("hud.level", ("level", r.Sim.Level)) : null;
                }
                var c = Card(); Line(c, info ?? Loc.T("save.err.corrupt"), 16, info != null ? K.Text : K.Warn, FontStyle.Bold);
                Line(c, System.IO.File.GetLastWriteTime(p).ToString("dd.MM.yyyy HH:mm"), 12, K.Dim);
                var row = K.Row(c); var armed = newGameArm == "del:" + p;
                K.Button(row.transform, armed ? Loc.T("slots.deleteConfirm") : Loc.T("slots.delete"), () =>
                {
                    if (newGameArm != "del:" + p) { newGameArm = "del:" + p; newGameArmUntil = Time.unscaledTime + 4; ShowMainMenu(); return; }
                    newGameArm = null; SaveStore.DeleteRaw(p); cityInfo.Remove(p); ShowMainMenu();
                }, armed ? K.Danger : K.PanelHi, armed ? Color.white : K.Warn, 13);
                K.Button(row.transform, Loc.T("slots.load"), () => OpenCity(p)).interactable = info != null;
            }
            if (!any) Line(content, Loc.T("slots.empty"), 14, K.Dim);
            K.Button(content, "+ " + Loc.T("slots.newSlot"), () => { if (StartNew("meadow")) CloseMenu(); }, K.PanelHi, K.Text);
            SaveTransfer(Card());
        }

        /// <summary>Açık şehri rafa kaldırır (Kayıtlı Şehirler). Yazılamazsa false: açık şehir değiştirilmez.</summary>
        bool ShelveCurrent()
        {
            if (!Started) return true;
            if (gc.SaveNow() && SaveStore.Shelve(gc.ExportText())) return true;
            ShowToast(Loc.T("save.err.write"), "warn"); return false;
        }

        void OpenCity(string path)
        {
            var r = Save.Deserialize(SaveStore.ReadRaw(path));
            if (!r.Ok) { ShowToast(Loc.T("save.err.corrupt"), "warn"); return; }
            if (!ShelveCurrent()) return;
            if (!gc.OpenCity(r)) { ShowToast(Loc.T("save.err.write"), "warn"); return; } // raftaki dosya yerinde kalır
            SaveStore.DeleteRaw(path); cityInfo.Remove(path); CloseMenu();
        }

        void CloseMenu()
        {
            menuOpen = false; menuPanel = null; gc.ResumeFrom("menu"); FitScale();
            if (menu) Destroy(menu.gameObject);
            menu = null;
        }

        // ================================================================== kayıt dışa / içe aktarma
        void SaveTransfer(Transform card)
        {
            Line(card, Loc.T("save.exportHint"), 12, K.Dim);
            K.Button(card, Loc.T("save.exportBtn"), () =>
            {
                var text = gc.ExportText();
                if (text == null) { ShowToast(Loc.T("save.exportNone"), "warn"); return; }
                var d = DateTime.Now; var name = $"cargo_export_{d:yyyyMMdd_HHmm}.json";
                var path = System.IO.Path.Combine(Application.persistentDataPath, name);
                var ok = SaveStore.WriteRaw(path, text, out _);
                GUIUtility.systemCopyBuffer = text;
                ShowToast(ok && !Phone.On ? Loc.T("save.exportedFile", ("name", path)) + " · " + Loc.T("save.exportedClipboard") : Loc.T("save.exportedClipboard"), "success");
            }, K.PanelHi, K.Text, 13);
            Line(card, Loc.T("save.importHint"), 12, K.Dim);
            if (!Phone.On) Line(card, L($"Kaynak: önce {SaveStore.ImportDropPath} dosyası, yoksa pano.", $"Source: {SaveStore.ImportDropPath} if present, otherwise the clipboard."), 11, K.Dim);
            K.Button(card, Loc.T("save.importCheck"), CheckImport, K.PanelHi, K.Text, 13);
            if (gc.CanUndoImport)
                K.Button(card, Loc.T("save.importUndo"), () => { if (gc.UndoImport()) ShowToast(Loc.T("save.importUndone"), "success"); else ShowToast(Loc.T("save.err.corrupt"), "warn"); }, K.PanelHi, K.Warn, 13);
        }

        /// <summary>Giriş ekranı açıkken soru hemen, oyunda sırayla gösterilir.</summary>
        void Ask(Action a) { if (menuOpen && !modalOpen) { modalOpen = true; a(); } else Enqueue(a); }

        void CheckImport()
        {
            var text = SaveStore.ReadRaw(SaveStore.ImportDropPath);
            if (string.IsNullOrWhiteSpace(text)) text = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(text)) { ShowToast(Loc.T("save.importErr.empty"), "warn"); return; }
            if (text.Length > 5 * 1024 * 1024) { ShowToast(Loc.T("save.importErr.too_large"), "warn"); return; }
            var r = Save.Deserialize(text);
            if (!r.Ok) { var k = "save.importErr." + r.Error; ShowToast(Loc.Has(k) ? Loc.T(k) : Loc.T("save.importErr.unknown"), "warn"); return; }
            var version = r.MigratedFrom ?? (int)SimVersion();
            Ask(() =>
            {
                var c = ModalCard(Loc.T("save.importTitle"));
                K.Label(c, Loc.T("save.importSummary", ("date", r.SavedAt ?? "?"), ("day", r.Sim.State.Day), ("cash", Loc.Money(r.Sim.State.Cash)), ("v", version)), 14);
                if (r.MigratedFrom != null) K.Label(c, Loc.T("save.importMigrated", ("v", r.MigratedFrom)), 13, K.Warn);
                K.Label(c, Loc.T("save.importBackupNote"), 12, K.Dim);
                K.Label(c, Loc.T("save.fact.purchases"), 12, K.Dim);
                var row = K.Row(c);
                K.Button(row.transform, Loc.T("common.cancel"), CloseModal, K.PanelHi, K.Text);
                K.Button(row.transform, Loc.T("save.importConfirm"), () =>
                {
                    CloseModal();
                    if (gc.ImportSave(r, out var err)) { SaveStore.DeleteRaw(SaveStore.ImportDropPath); ShowToast(Loc.T("save.imported"), "success"); if (menuOpen) ShowMainMenu(); }
                    else ShowToast(Loc.T("save.importErr." + (err ?? "write")), "warn");
                });
            });
        }

        static double SimVersion() => CargoDistrict.Sim.Sim.SAVE_VERSION;
    }
}
