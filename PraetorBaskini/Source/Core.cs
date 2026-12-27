using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace PraetorBaskini
{
    public static class Ayar
    {
        public const int BeklemeTick = 3600;        // 60 saniye (1x hız)
        public const int MekikBeklemeTick = 120000; // 2 oyun günü
        public const int HucumGecikmeTick = 7500;   // 3 oyun saati
    }

    [StaticConstructorOnStartup]
    public static class Baslat
    {
        static Baslat()
        {
            new Harmony("praetor.baskini").PatchAll();
            ThingDef vanilla = DefDatabase<ThingDef>.GetNamedSilentFail("Shuttle");
            if (vanilla?.graphic == null) return;
            foreach (string ad in new[] { "PB_Shuttle", "PB_TroopShip", "PB_ShuttleIncoming", "PB_ShuttleLeaving" })
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamed(ad);
                d.graphicData = vanilla.graphicData;
                d.graphic = vanilla.graphic;
                d.size = vanilla.size;
                d.uiIcon = vanilla.uiIcon;
            }
        }
    }

    public static class Yardim
    {
        public static ThingDef Def(string ad) => DefDatabase<ThingDef>.GetNamed(ad);
        public static Faction Imparatorluk => Find.FactionManager.FirstFactionOfDef(FactionDefOf.Empire);

        public static bool PraetorMu(Pawn p)
        {
            Faction f = Imparatorluk;
            RoyalTitleDef esik = DefDatabase<RoyalTitleDef>.GetNamedSilentFail("Praetor");
            if (f == null || esik == null || p?.royalty == null) return false;
            RoyalTitleDef unvan = p.royalty.GetCurrentTitle(f);
            return unvan != null && unvan.seniority >= esik.seniority;
        }

        public static bool YerBul(Map map, IntVec3 merkez, List<CellRect> dolu, out IntVec3 sonuc)
        {
            IntVec2 boyut = Def("PB_Shuttle").size;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(merkez, 55f, true))
            {
                CellRect alan = GenAdj.OccupiedRect(c, Rot4.North, boyut);
                CellRect genis = alan.ExpandedBy(1);
                if (dolu.Any(r => r.Overlaps(genis))) continue;
                if (!genis.Cells.All(x => x.InBounds(map) && x.Standable(map) && !x.Roofed(map) && x.GetEdifice(map) == null)) continue;
                dolu.Add(alan);
                sonuc = c;
                return true;
            }
            sonuc = merkez;
            return false;
        }
    }

    public static class Talep
    {
        public static string Engel(Pawn konusan)
        {
            if (!Yardim.PraetorMu(konusan)) return "En az Praetor unvanı gerekli";
            if (konusan.Map == null || !konusan.Map.IsPlayerHome) return "Yalnızca kolonindeyken";
            int kalan = Current.Game.GetComponent<GameComponent_Baskin>().sonTalep + Ayar.BeklemeTick - Find.TickManager.TicksGame;
            if (kalan > 0) return "Bekleme süresi: " + Mathf.CeilToInt(kalan / 60f) + " sn";
            if (Find.Maps.Any(m => m.GetComponent<MapComponent_Baskin>().MekikVar)) return "Zaten süren bir baskın var";
            return null;
        }

        public static void HedefSec(Map ev)
        {
            CameraJumper.TryShowWorld();
            Find.WorldTargeter.BeginTargeting(delegate (GlobalTargetInfo t)
            {
                Settlement us = t.WorldObject as Settlement;
                if (us == null || us.Faction == null || !us.Faction.HostileTo(Faction.OfPlayer) || us.HasMap)
                {
                    Messages.Message("Düşman bir üs seçmelisin.", MessageTypeDefOf.RejectInput, false);
                    return false;
                }
                MekikCagir(ev, us);
                return true;
            }, false, null, true);
        }

        static void MekikCagir(Map ev, Settlement hedef)
        {
            if (!Yardim.YerBul(ev, DropCellFinder.TradeDropSpot(ev), new List<CellRect>(), out IntVec3 yer))
            {
                Messages.Message("Mekiğin inebileceği açık alan yok.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            Thing mekik = ThingMaker.MakeThing(Yardim.Def("PB_Shuttle"));
            mekik.SetFaction(Faction.OfPlayer);
            SkyfallerMaker.SpawnSkyfaller(Yardim.Def("PB_ShuttleIncoming"), mekik, yer, ev);
            ev.GetComponent<MapComponent_Baskin>().Bekle(mekik, hedef);
            Current.Game.GetComponent<GameComponent_Baskin>().sonTalep = Find.TickManager.TicksGame;
            IzinleriTuket();
            Find.LetterStack.ReceiveLetter("Baskın mekiği", "Mekik iki gün bekleyecek. Yükle, en az bir Praetor bindir ve gönder. Hazır izinleriniz harcandı.",
                LetterDefOf.PositiveEvent, new TargetInfo(yer, ev));
        }

        static void IzinleriTuket()
        {
            Faction f = Yardim.Imparatorluk;
            foreach (Pawn p in Find.Maps.SelectMany(m => m.mapPawns.FreeColonists).ToList())
            {
                if (p.royalty == null) continue;
                foreach (FactionPermit izin in p.royalty.AllFactionPermits)
                    if (izin.Faction == f && !izin.OnCooldown) izin.Notify_Used();
            }
        }
    }

    public class CompBaskinShuttle : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra()) yield return g;
            if (!parent.Spawned) yield break;
            MapComponent_Baskin mc = parent.Map.GetComponent<MapComponent_Baskin>();
            if (mc.mekik != parent) yield break;
            Command_Action komut = new Command_Action
            {
                defaultLabel = "Gönder",
                defaultDesc = "Mekiği kaldır.",
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LaunchShip", false) ?? BaseContent.BadTex,
                action = mc.Gonder
            };
            string engel = mc.GondermeEngeli();
            if (engel != null) komut.Disable(engel);
            yield return komut;
        }
    }

    public class Borc : IExposable
    {
        public Quest gorev;
        public MapParent ev;
        public Faction dusman;
        public int saldiriTick;
        public bool saldirdi;

        public void ExposeData()
        {
            Scribe_References.Look(ref gorev, "gorev");
            Scribe_References.Look(ref ev, "ev");
            Scribe_References.Look(ref dusman, "dusman");
            Scribe_Values.Look(ref saldiriTick, "saldiriTick");
            Scribe_Values.Look(ref saldirdi, "saldirdi");
        }
    }

    public class GameComponent_Baskin : GameComponent
    {
        public int sonTalep = -999999;
        List<Borc> borclar = new List<Borc>();

        public GameComponent_Baskin(Game game) { }

        public void BorcBaslat(Map ev, Faction dusman)
        {
            Quest q = QuestUtility.GenerateQuestAndMakeAvailable(DefDatabase<QuestScriptDef>.GetNamed("PB_Bedel"), new Slate());
            if (q.State == QuestState.NotYetAccepted) q.Accept(null);
            QuestUtility.SendLetterQuestAvailable(q);
            borclar.Add(new Borc { gorev = q, ev = ev.Parent, dusman = dusman, saldiriTick = Find.TickManager.TicksGame + 60000 });
        }

        public override void GameComponentTick()
        {
            int simdi = Find.TickManager.TicksGame;
            if (simdi % 250 != 0) return;
            for (int i = borclar.Count - 1; i >= 0; i--)
            {
                Borc b = borclar[i];
                if (b.gorev == null || b.gorev.State != QuestState.Ongoing) { borclar.RemoveAt(i); continue; }
                Map map = b.ev?.Map ?? Find.AnyPlayerHomeMap;
                if (map == null || simdi < b.saldiriTick) continue;
                if (!b.saldirdi)
                {
                    IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
                    parms.forced = true;
                    if (b.dusman != null && !b.dusman.defeated && b.dusman.HostileTo(Faction.OfPlayer)) parms.faction = b.dusman;
                    b.saldirdi = IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
                    if (!b.saldirdi) b.dusman = null;
                    b.saldiriTick = simdi + 2500;
                }
                else if (!GenHostility.AnyHostileActiveThreatToPlayer(map))
                {
                    b.gorev.End(QuestEndOutcome.Success);
                    borclar.RemoveAt(i);
                }
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref sonTalep, "sonTalep", -999999);
            Scribe_Collections.Look(ref borclar, "borclar", LookMode.Deep);
            if (borclar == null) borclar = new List<Borc>();
        }
    }

    public class QuestNode_Bedel : QuestNode
    {
        protected override void RunInt() { }
        protected override bool TestRunInt(Slate slate) => true;
    }

    [HarmonyPatch(typeof(FactionDialogMaker), nameof(FactionDialogMaker.FactionDialogFor))]
    public static class Patch_Diyalog
    {
        static void Postfix(DiaNode __result, Pawn negotiator, Faction faction)
        {
            if (__result == null || faction?.def != FactionDefOf.Empire || faction.PlayerRelationKind != FactionRelationKind.Ally) return;
            DiaOption secenek = new DiaOption("Baskın talep et (izinler harcanır, yağma yok, bedel görevi)");
            string engel = Talep.Engel(negotiator);
            if (engel != null) secenek.Disable(engel);
            else
            {
                Map ev = negotiator.Map;
                secenek.action = () => Talep.HedefSec(ev);
                secenek.resolveTree = true;
            }
            __result.options.Insert(Math.Max(0, __result.options.Count - 1), secenek);
        }
    }

    // Baskın haritasından yürüyerek veya kervan kurarak eşya kaçırılamaz.
    [HarmonyPatch(typeof(ExitMapGrid), nameof(ExitMapGrid.MapUsesExitGrid), MethodType.Getter)]
    public static class Patch_Cikis
    {
        static void Postfix(Map ___map, ref bool __result)
        {
            if (___map.GetComponent<MapComponent_Baskin>()?.baskinHaritasi == true) __result = false;
        }
    }

    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.GetGizmos))]
    public static class Patch_Kervan
    {
        static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, FormCaravanComp __instance)
        {
            Map map = (__instance.parent as MapParent)?.Map;
            if (map != null && map.GetComponent<MapComponent_Baskin>().baskinHaritasi) yield break;
            foreach (Gizmo g in __result) yield return g;
        }
    }
}
