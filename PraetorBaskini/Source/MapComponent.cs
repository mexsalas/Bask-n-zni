using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace PraetorBaskini
{
    public class MapComponent_Baskin : MapComponent
    {
        public Thing mekik;
        public bool baskinHaritasi;
        int sonTarih = -1;
        int hucumTick = -1;
        Settlement hedef;
        MapParent ev;
        Faction dusman;
        List<Thing> askerMekikleri = new List<Thing>();
        List<Pawn> askerler = new List<Pawn>();
        List<int> kendiKimlikler = new List<int>();
        Dictionary<string, int> kendiYiginlar = new Dictionary<string, int>();

        public MapComponent_Baskin(Map map) : base(map) { }

        public bool MekikVar => mekik != null && !mekik.Destroyed;

        public void Bekle(Thing yeniMekik, Settlement us)
        {
            mekik = yeniMekik;
            hedef = us;
            baskinHaritasi = false;
            sonTarih = Find.TickManager.TicksGame + Ayar.MekikBeklemeTick;
        }

        public override void MapComponentTick()
        {
            int simdi = Find.TickManager.TicksGame;
            if (!baskinHaritasi)
            {
                if (MekikVar && mekik.Spawned && simdi >= sonTarih)
                {
                    foreach (Thing t in YukuAl()) Koy(t, mekik.Position, map);
                    Kaldir(mekik);
                    mekik = null;
                    Messages.Message("Baskın mekiği beklemekten vazgeçip ayrıldı.", MessageTypeDefOf.NegativeEvent);
                }
                return;
            }

            for (int i = askerMekikleri.Count - 1; i >= 0; i--)
            {
                Thing gemi = askerMekikleri[i];
                if (gemi == null || !gemi.Spawned) continue;
                MangaIndir(gemi.Position);
                Kaldir(gemi);
                askerMekikleri.RemoveAt(i);
            }

            if (hucumTick > 0 && simdi >= hucumTick && askerMekikleri.Count == 0)
            {
                hucumTick = -1;
                Hucum();
            }
        }

        // ---------- Gönderme ----------

        public string GondermeEngeli()
        {
            CompTransporter yuk = mekik.TryGetComp<CompTransporter>();
            List<Pawn> binenler = yuk.innerContainer.OfType<Pawn>().ToList();
            if (!baskinHaritasi)
            {
                if (!binenler.Any(Yardim.PraetorMu)) return "En az bir Praetor binmeli";
                if (hedef == null || !hedef.Spawned || hedef.HasMap) return "Hedef üs artık uygun değil";
            }
            else
            {
                if (!binenler.Any(p => p.IsColonist)) return "En az bir kolonist binmeli";
                if (map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Count > 0) return "Geride koloniden kimse kalamaz";
            }
            return null;
        }

        public void Gonder()
        {
            if (GondermeEngeli() != null) return;
            if (baskinHaritasi) EveDon();
            else LongEventHandler.QueueLongEvent(BaskinaGit, "GeneratingMapForNewEncounter", false, null);
        }

        void BaskinaGit()
        {
            Settlement us = hedef;
            Faction imp = Yardim.Imparatorluk;
            if (!imp.HostileTo(us.Faction)) imp.SetRelationDirect(us.Faction, FactionRelationKind.Hostile, false);
            // Harita önce üretilir: hata olursa yük mekikte kalır.
            Map yeni = GetOrGenerateMapUtility.GetOrGenerateMap(us.Tile, null);
            List<Thing> yuk = YukuAl();
            Kaldir(mekik);
            mekik = null;
            yeni.GetComponent<MapComponent_Baskin>().Vardi(yuk, us.Faction, map.Parent);
        }

        void Vardi(List<Thing> yuk, Faction hedefFaksiyon, MapParent evHaritasi)
        {
            baskinHaritasi = true;
            ev = evHaritasi;
            dusman = hedefFaksiyon;
            kendiKimlikler.Clear();
            kendiYiginlar.Clear();
            askerler.Clear();
            askerMekikleri.Clear();

            IntVec3[] kenarlar =
            {
                new IntVec3(20, 0, map.Size.z / 2), new IntVec3(map.Size.x - 21, 0, map.Size.z / 2),
                new IntVec3(map.Size.x / 2, 0, 20), new IntVec3(map.Size.x / 2, 0, map.Size.z - 21)
            };
            List<CellRect> dolu = new List<CellRect>();
            Yardim.YerBul(map, kenarlar.RandomElement(), dolu, out IntVec3 yer);

            mekik = ThingMaker.MakeThing(Yardim.Def("PB_Shuttle"));
            mekik.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(mekik, yer, map);

            foreach (Thing t in yuk)
            {
                Kaydet(t);
                Koy(t, yer, map);
            }

            for (int i = 0; i < 3; i++)
            {
                if (!Yardim.YerBul(map, yer, dolu, out IntVec3 c)) c = yer;
                Thing gemi = ThingMaker.MakeThing(Yardim.Def("PB_TroopShip"));
                askerMekikleri.Add(gemi);
                SkyfallerMaker.SpawnSkyfaller(Yardim.Def("PB_ShuttleIncoming"), gemi, c, map);
            }

            ThingDef isin = DefDatabase<ThingDef>.GetNamedSilentFail("OrbitalTargeterPowerBeam");
            if (isin != null)
                DropPodUtility.DropThingsNear(yer, map, new List<Thing> { ThingMaker.MakeThing(isin) }, forbid: false);

            hucumTick = Find.TickManager.TicksGame + Ayar.HucumGecikmeTick;
            Current.Game.CurrentMap = map;
            CameraJumper.TryJump(yer, map);
            Find.LetterStack.ReceiveLetter("Baskın başladı",
                "İmparatorluk askerleri iniyor, yörünge ışını hedefleyicisi kapsülle geliyor. Askerler 3 saat sonra hücum edecek. Buradan hiçbir şey götüremezsiniz.",
                LetterDefOf.NeutralEvent, mekik);
        }

        // ---------- Askerler ----------

        void MangaIndir(IntVec3 yer)
        {
            Faction imp = Yardim.Imparatorluk;
            List<PawnKindDef> havuz = new[] { "Empire_Fighter_Trooper", "Empire_Fighter_Janissary", "Empire_Fighter_Cataphract" }
                .Select(a => DefDatabase<PawnKindDef>.GetNamedSilentFail(a)).Where(k => k != null).ToList();
            if (havuz.Count == 0) return;
            List<Pawn> manga = new List<Pawn>();
            for (int i = 0; i < 4; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(havuz.RandomElement(), imp);
                Koy(p, yer, map);
                manga.Add(p);
            }
            askerler.AddRange(manga);
            LordMaker.MakeNewLord(imp, new LordJob_DefendPoint(yer), map, manga);
        }

        void Hucum()
        {
            Faction imp = Yardim.Imparatorluk;
            List<Pawn> hazir = askerler.Where(p => p != null && p.Spawned && p.Map == map && !p.Downed).ToList();
            foreach (Lord lord in hazir.Select(p => p.GetLord()).Where(l => l != null).Distinct().ToList())
                map.lordManager.RemoveLord(lord);
            if (hazir.Count == 0) return;
            LordMaker.MakeNewLord(imp, new LordJob_AssaultColony(imp, canKidnap: false, canTimeoutOrFlee: false, canSteal: false), map, hazir);
            Messages.Message("İmparatorluk askerleri hücuma geçti!", hazir[0], MessageTypeDefOf.PositiveEvent);
        }

        // ---------- Dönüş ve yağma yasağı ----------

        void EveDon()
        {
            Map hedefEv = ev?.Map ?? Find.AnyPlayerHomeMap;
            if (hedefEv == null) return;
            IntVec3 cikis = mekik.Position;
            List<Thing> yuk = YukuAl();
            YagmayiAyikla(yuk, cikis);
            Kaldir(mekik);
            mekik = null;
            hucumTick = -1;

            Yardim.YerBul(hedefEv, DropCellFinder.TradeDropSpot(hedefEv), new List<CellRect>(), out IntVec3 yer);
            foreach (Thing t in yuk) Koy(t, yer, hedefEv);
            SkyfallerMaker.SpawnSkyfaller(Yardim.Def("PB_ShuttleLeaving"), yer, hedefEv);
            Current.Game.CurrentMap = hedefEv;
            CameraJumper.TryJump(yer, hedefEv);
            Current.Game.GetComponent<GameComponent_Baskin>().BorcBaslat(hedefEv, dusman);
        }

        static IEnumerable<Thing> Uzerindekiler(Pawn p)
        {
            if (p.apparel != null) foreach (Apparel a in p.apparel.WornApparel) yield return a;
            if (p.equipment != null) foreach (ThingWithComps e in p.equipment.AllEquipmentListForReading) yield return e;
            if (p.inventory != null) foreach (Thing t in p.inventory.innerContainer) yield return t;
            if (p.carryTracker != null) foreach (Thing t in p.carryTracker.innerContainer) yield return t;
        }

        static string Anahtar(Thing t) => t.def.defName + "|" + t.Stuff?.defName;

        void Kaydet(Thing t)
        {
            if (t is Pawn p)
            {
                kendiKimlikler.Add(p.thingIDNumber);
                foreach (Thing x in Uzerindekiler(p).ToList()) Kaydet(x);
            }
            else if (t.def.stackLimit > 1)
            {
                kendiYiginlar.TryGetValue(Anahtar(t), out int adet);
                kendiYiginlar[Anahtar(t)] = adet + t.stackCount;
            }
            else kendiKimlikler.Add(t.thingIDNumber);
        }

        int Tutulabilir(Thing t)
        {
            if (t.def.stackLimit <= 1) return kendiKimlikler.Contains(t.thingIDNumber) ? t.stackCount : 0;
            kendiYiginlar.TryGetValue(Anahtar(t), out int kalan);
            int tut = Math.Min(kalan, t.stackCount);
            kendiYiginlar[Anahtar(t)] = kalan - tut;
            return tut;
        }

        void YagmayiAyikla(List<Thing> yuk, IntVec3 yer)
        {
            foreach (Thing t in yuk.ToList())
            {
                Pawn p = t as Pawn ?? (t as Corpse)?.InnerPawn;
                if (p != null && kendiKimlikler.Contains(p.thingIDNumber))
                {
                    foreach (Thing x in Uzerindekiler(p).ToList())
                    {
                        int fazla = x.stackCount - Tutulabilir(x);
                        if (fazla <= 0) continue;
                        if (x is Apparel a && p.apparel != null && p.apparel.WornApparel.Contains(a))
                        {
                            p.apparel.Remove(a);
                            Koy(a, yer, map);
                        }
                        else if (x is ThingWithComps e && p.equipment != null && p.equipment.AllEquipmentListForReading.Contains(e))
                        {
                            p.equipment.Remove(e);
                            Koy(e, yer, map);
                        }
                        else Koy(x.SplitOff(fazla), yer, map);
                    }
                    continue;
                }
                int tut = p == null ? Tutulabilir(t) : 0;
                if (tut <= 0)
                {
                    yuk.Remove(t);
                    Koy(t, yer, map);
                }
                else if (tut < t.stackCount) Koy(t.SplitOff(t.stackCount - tut), yer, map);
            }
        }

        // ---------- Ortak ----------

        List<Thing> YukuAl()
        {
            CompTransporter yuk = mekik.TryGetComp<CompTransporter>();
            List<Thing> liste = yuk.innerContainer.ToList();
            foreach (Thing t in liste) yuk.innerContainer.Remove(t);
            yuk.CancelLoad(); // kap boş; yalnızca yükleme görevlerini temizler
            return liste;
        }

        static void Koy(Thing t, IntVec3 yer, Map harita) => GenPlace.TryPlaceThing(t, yer, harita, ThingPlaceMode.Near);

        static void Kaldir(Thing gemi)
        {
            IntVec3 yer = gemi.Position;
            Map harita = gemi.Map;
            gemi.Destroy(DestroyMode.Vanish);
            SkyfallerMaker.SpawnSkyfaller(Yardim.Def("PB_ShuttleLeaving"), yer, harita);
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref mekik, "mekik");
            Scribe_Values.Look(ref baskinHaritasi, "baskinHaritasi");
            Scribe_Values.Look(ref sonTarih, "sonTarih", -1);
            Scribe_Values.Look(ref hucumTick, "hucumTick", -1);
            Scribe_References.Look(ref hedef, "hedef");
            Scribe_References.Look(ref ev, "ev");
            Scribe_References.Look(ref dusman, "dusman");
            Scribe_Collections.Look(ref askerMekikleri, "askerMekikleri", LookMode.Reference);
            Scribe_Collections.Look(ref askerler, "askerler", LookMode.Reference);
            Scribe_Collections.Look(ref kendiKimlikler, "kendiKimlikler", LookMode.Value);
            Scribe_Collections.Look(ref kendiYiginlar, "kendiYiginlar", LookMode.Value, LookMode.Value);
            if (askerMekikleri == null) askerMekikleri = new List<Thing>();
            if (askerler == null) askerler = new List<Pawn>();
            if (kendiKimlikler == null) kendiKimlikler = new List<int>();
            if (kendiYiginlar == null) kendiYiginlar = new Dictionary<string, int>();
        }
    }
}
