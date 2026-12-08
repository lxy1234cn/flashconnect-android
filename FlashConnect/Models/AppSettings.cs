namespace FlashConnect.Models;

public class AppSettings
{
    public string DirectDns { get; set; } = "https://223.5.5.5/dns-query";
    public bool InitialSetupDone { get; set; }
}
