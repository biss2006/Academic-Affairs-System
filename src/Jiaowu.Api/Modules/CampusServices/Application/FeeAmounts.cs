using System.Text.Json;

namespace Jiaowu.Api.Modules.CampusServices.Application;

internal static class FeeAmounts
{
    public static decimal[] Amounts(string json) => JsonSerializer.Deserialize<decimal[]>(json) ?? [];
    public static bool ValidMoney(decimal amount) => amount > 0 && amount <= 99999999.99m && decimal.Round(amount, 2) == amount;
}
