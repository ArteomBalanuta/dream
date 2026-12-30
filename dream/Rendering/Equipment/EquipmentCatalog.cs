using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.Equipment;

public sealed class EquipmentCatalog : IEquipmentCatalog
{
    public static IEquipmentCatalog Shipped => throw new NotImplementedException();

    public static IEquipmentCatalog Load(string folder, Action<string> log) => throw new NotImplementedException();

    public IReadOnlyList<EquipmentItem> Items => throw new NotImplementedException();

    public IReadOnlyList<EquipmentSet> Sets => throw new NotImplementedException();

    public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot) => throw new NotImplementedException();

    public bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item) => throw new NotImplementedException();

    public EquipmentItem Resolve(EquipmentSlot slot, string visualId) => throw new NotImplementedException();

    public EquipmentItem WithoutModel(EquipmentItem item) => throw new NotImplementedException();
}
