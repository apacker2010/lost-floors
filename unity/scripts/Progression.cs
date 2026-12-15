// Lost Floors: coins, XP, levels, golf balls and monster unlocks (Andrew's rules), ported from the web version.
using UnityEngine;

[System.Serializable]
public class Profile
{
    public int coins, xp, level = 1, golf, color, fur, monster;

    public const int XP_START = 50, XP_STEP = 25, MAX_LEVEL = 1000, GOLF_PER_LEVEL = 20;
    // [coins, xp] deals at the Trading Post
    public static readonly int[,] XP_DEALS = { { 100, 10 }, { 1000, 100 }, { 3000, 300 } };
    // monster unlock levels: Stalker, Butcher, Impaler, Crusher, Grim Reaper
    public static readonly int[] MONSTER_LEVEL = { 1, 20, 40, 60, 80 };

    public int XpNeeded() => XP_START + (level - 1) * XP_STEP;   // 50, 75, 100, ...

    public void AddXP(int amount)
    {
        xp += amount;
        while (level < MAX_LEVEL && xp >= XpNeeded()) { xp -= XpNeeded(); level++; golf += GOLF_PER_LEVEL; }
        Save();
    }
    public bool BuyXP(int deal)
    {
        int cost = XP_DEALS[deal, 0]; if (coins < cost) return false;
        coins -= cost; AddXP(XP_DEALS[deal, 1]); return true;
    }
    public bool MonsterUnlocked(int i) => level >= MONSTER_LEVEL[i];

    public void Save() { PlayerPrefs.SetString("lostfloors.profile", JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
    public static Profile Load()
    {
        var s = PlayerPrefs.GetString("lostfloors.profile", "");
        return string.IsNullOrEmpty(s) ? new Profile() : JsonUtility.FromJson<Profile>(s);
    }
}
