namespace HomeDevice.Core.Entities;

public class Floor
{
    public const int NameMaxLength = 20;

    public int Id { get; set; }

    /// <summary>樓層名稱，例如 1F（唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>顯示排序</summary>
    public int SortOrder { get; set; }

    public ICollection<Room> Rooms { get; set; } = new List<Room>();
}
