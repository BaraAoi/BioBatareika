using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

public class BioBatteryModSettings : ModSettings
{
    /// <summary>Responsible mode: autosave right after bad events start, so reloading can't undo them.</summary>
    public bool responsibleMode = true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref responsibleMode, "responsibleMode", true);
    }
}

public class BioBatteryMod : Mod
{
    public static BioBatteryModSettings SettingsInstance { get; private set; }

    private BioBatteryModSettings settings;

    public BioBatteryMod(ModContentPack content) : base(content)
    {
        settings = GetSettings<BioBatteryModSettings>();
        SettingsInstance = settings;
    }

    public override string SettingsCategory() => "Bio Batareika";

    public override void DoSettingsWindowContents(Rect inRect)
    {
        Listing_Standard listing = new Listing_Standard();
        listing.Begin(inRect);
        bool responsible = settings.responsibleMode;
        listing.CheckboxLabeled("BioBattery_ResponsibleMode".Translate(), ref responsible,
            "BioBattery_ResponsibleModeTip".Translate());
        if (responsible != settings.responsibleMode)
        {
            settings.responsibleMode = responsible;
        }
        listing.Gap(6f);
        listing.Label("BioBattery_SettingsNote".Translate());
        listing.End();
        base.DoSettingsWindowContents(inRect);
    }

    public override void WriteSettings()
    {
        base.WriteSettings();
    }
}
