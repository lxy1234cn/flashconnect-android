namespace FlashConnect.Models;

public class WireGuardConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = "";
    public string PrivateKey { get; set; } = "";
    public string PublicKey { get; set; } = "";
    public string Endpoint { get; set; } = "";
    public int EndpointPort { get; set; } = 51820;
    public string Address { get; set; } = "";
    public string Dns { get; set; } = "8.8.8.8";
    public string AllowedIPs { get; set; } = "0.0.0.0/0";
}
