namespace EftUnlock.Infrastructure.Queries;

public sealed record CuratedSearchItem(string RequestedName, string CanonicalName, string TarkovId);

public static class CuratedSearchPreview
{
    public static IReadOnlyList<CuratedSearchItem> Ammo { get; } = Array.AsReadOnly<CuratedSearchItem>([
        new("5.45x39mm 7N40", "5.45x39mm 7N40", "61962b617c6c7b169525f168"),
        new("5.45x39mm BP gs", "5.45x39mm BP gs", "56dfef82d2720bbd668b4567"),
        new("5.56x45mm M855A1", "5.56x45mm M855A1", "54527ac44bdc2d36668b4567"),
        new("5.56x45mm M855", "5.56x45mm M855", "54527a984bdc2d4e668b4567"),
        new("7.62x39mm BP gzh", "7.62x39mm BP gzh", "59e0d99486f7744a32234762"),
        new("7.62x39mm PS gzh", "7.62x39mm PS gzh", "5656d7c34bdc2d9d198b4587"),
        new(".300 Blackout AP", ".300 Blackout AP", "5fd20ff893a8961fc660a954"),
        new(".300 Blackout BCP FMJ", ".300 Blackout BCP FMJ", "5fbe3ffdf8b6a877a729ea82"),
        new(".300 Blackout CBJ", ".300 Blackout CBJ", "64b8725c4b75259c590fa899"),
        new("7.62x51mm M61", "7.62x51mm M61", "5a6086ea4f39f99cd479502f"),
        new("7.62x51mm M80", "7.62x51mm M80", "58dd3ad986f77403051cba8f"),
        new("7.62x51mm M80A1", "7.62x51mm M80A1", "6768c25aa7b238f14a08d3f6"),
        new("7.62x54mm R LPS gzh", "7.62x54mm R LPS gzh", "5887431f2459777e1612938f"),
        new("7.62x54mm R PS gzh", "7.62x54mm R PS gzh", "59e77a2386f7742ee578960a"),
        new("12/70 Flechette", "12/70 flechette", "5d6e6911a4b9361bd5780d52"),
        new("12/70 Piranha", "12/70 Piranha", "64b8ee384b75259c590fa89b"),
        new("9x19mm AP 6.3", "9x19mm AP 6.3", "5c925fa22e221601da359b7b"),
        new("9x19mm PBP gzh", "9x19mm PBP gzh", "5efb0da7a29a85116f6ea05f"),
    ]);

    // Only real ammoBox-category packs with acquisition data are configured. Packs
    // that currently have no acquisition method remain absent and are never forced
    // into a mode's preview.
    public static IReadOnlyList<CuratedSearchItem> AmmoBoxes { get; } = Array.AsReadOnly<CuratedSearchItem>([
        new("5.45x39mm 7N40", "5.45x39mm 7N40 ammo pack (120 pcs)", "6570900858b315e8b70a8a98"),
        new("5.45x39mm 7N40", "5.45x39mm 7N40 ammo pack (30 pcs)", "64898602f09d032aa9399d56"),
        new("5.56x45mm M855A1", "5.56x45mm M855A1 ammo pack (100 pcs)", "65702652cfc010a0f5006a53"),
        new("5.56x45mm M855A1", "5.56x45mm M855A1 ammo pack (50 pcs)", "657024e3c5d7d4cb4d07856a"),
        new("5.56x45mm M855", "5.56x45mm M855 ammo pack (100 pcs)", "6570264d1419851aef03e736"),
        new("7.62x39mm BP gzh", "7.62x39mm BP gzh ammo pack (20 pcs)", "64acea16c4eda9354b0226b0"),
        new("7.62x39mm PS gzh", "7.62x39mm PS gzh ammo pack (20 pcs)", "5649ed104bdc2d3d1c8b458b"),
        new(".300 Blackout CBJ", ".300 Blackout CBJ ammo pack (50 pcs)", "657023a9126cc4a57d0e17a6"),
        new("7.62x51mm M61", "7.62x51mm M61 ammo pack (20 pcs)", "6570254fcfc010a0f5006a22"),
        new("7.62x51mm M80", "7.62x51mm M80 ammo pack (20 pcs)", "65702558cfc010a0f5006a25"),
        new("7.62x51mm M80A1", "7.62x51mm M80A1 ammo pack (20 pcs)", "6769b8e3c1a1466c850658a8"),
        new("7.62x54mm R PS gzh", "7.62x54mm R PS gzh ammo pack (20 pcs)", "6570257cc5d7d4cb4d078579"),
        new("12/70 Flechette", "12/70 flechette ammo pack (25 pcs)", "65702474bfc87b3a34093226"),
        new("9x19mm PBP gzh", "9x19mm PBP ammo pack (50 pcs)", "648987d673c462723909a151"),
    ]);

    public static IReadOnlyList<CuratedSearchItem> Armor { get; } = Array.AsReadOnly<CuratedSearchItem>([
        new("6B43 Zabralo-Sh body armor", "6B43 Zabralo-Sh body armor (EMR)", "545cdb794bdc2d3a198b456a"),
        new("Redut-T5 body armor", "FORT Redut-T5 body armor (Smog)", "5ca21c6986f77479963115a7"),
        new("6B45 body armor", "6B45 body armor (EMR)", "68948a95d8f2b85fb705e2a6"),
        new("NFM THOR Integrated Carrier", "NFM THOR Integrated Carrier body armor", "60a283193cb70855c43a381d"),
        new("IOTV Gen4 body armor (Full Protection)", "IOTV Gen4 body armor (Full Protection Kit, MultiCam)", "5b44cd8b86f774503d30cba2"),
        new("Redut-M body armor", "FORT Redut-M body armor", "5ca2151486f774244a3b8d30"),
        new("BNTI Gzhel-K body armor", "BNTI Gzhel-K body armor", "5ab8e79e86f7742d8b372e78"),
        new("Defender-2 body armor (Flecktarn)", "FORT Defender-2 body armor (Flecktarn)", "69b11935f3783ec37c03a105"),
        new("6B23-2 body armor", "6B23-2 body armor (Mountain Flora)", "5c0e57ba86f7747fa141986d"),
        new("Interceptor OTV body armor (Woodland)", "Interceptor OTV body armor (Woodland)", "68a89942431252e29a02dbf6"),
        new("ANA Tactical M2 plate carrier (OD Green)", "ANA Tactical M2 plate carrier (OD Green)", "5ab8dced86f774646209ec87"),
        new("Strandhogg", "First Spear Strandhogg plate carrier (Ranger Green)", "61bcc89aef0f505f0c6cd0fc"),
        new("Ars Arma A18 Skanda plate carrier", "Ars Arma A18 Skanda plate carrier (MultiCam)", "5d5d87f786f77427997cfaef"),
        new("Trooper (Coyote)", "HighCom Trooper TFO body armor (Coyote)", "67ab2f94dafe3b22670c912c"),
    ]);

    public static bool IsTargetCategory(string? category) => category is "ammo" or "ammoBox" or "armor" or "armorPlate";

    public static IReadOnlyList<CuratedSearchItem> PriorityFor(string category) => category switch
    {
        "ammo" => Ammo,
        "ammoBox" => AmmoBoxes,
        "armor" => Armor,
        _ => []
    };
}
