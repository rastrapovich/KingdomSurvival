// 06.12.2026: деньги в надписях для игрока — серебро (канон §2.2.1: серебро
// на вес и обмен). Внутренние имена (ArmyGold, Price) не меняются; здесь —
// только то, как сумма читается на экране.
public static class CurrencyText
{
    public const string Unit = "серебра";

    // «5 серебра».
    public static string Amount(int value) => value + " " + Unit;
}
