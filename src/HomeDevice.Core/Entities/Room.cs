namespace HomeDevice.Core.Entities;

public class Room
{
    public const int NameMaxLength = 30;

    public int Id { get; set; }

    public int FloorId { get; set; }

    public Floor Floor { get; set; } = null!;

    /// <summary>房間名稱（同一樓層內唯一；不同樓層可以都有「房間A」）</summary>
    public string Name { get; set; } = string.Empty;

    public ICollection<Device> Devices { get; set; } = new List<Device>();
}
