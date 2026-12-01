/// <summary>Каналы кодовой громкости: микшера в проекте нет, поэтому делим сами.</summary>
public enum AudioChannel
{
    Master = 0,
    Music = 1,
    Ui = 2,
    Ambience = 3,
    Combat = 4,
    Footsteps = 5
}