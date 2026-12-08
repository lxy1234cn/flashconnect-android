using System.Text.Json.Serialization;

namespace FlashConnect.Models;

public class ApiResponse
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("msg")]
    public string Msg { get; set; } = "";
}

public class ApiResponse<T> : ApiResponse
{
    [JsonPropertyName("data")]
    public T? Data { get; set; }
}

public class LoginRequest
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = "";

    [JsonPropertyName("password")]
    public string Password { get; set; } = "";
}

public class RegisterRequest
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = "";

    [JsonPropertyName("password")]
    public string Password { get; set; } = "";
}

public class SubscriptionResponse
{
    [JsonPropertyName("hasSubscription")]
    public bool HasSubscription { get; set; }

    [JsonPropertyName("packageId")]
    public string? PackageId { get; set; }

    [JsonPropertyName("packageName")]
    public string? PackageName { get; set; }

    [JsonPropertyName("expireDate")]
    public DateTime? ExpireDate { get; set; }

    [JsonPropertyName("expired")]
    public bool Expired { get; set; }

    [JsonPropertyName("daysRemaining")]
    public int DaysRemaining { get; set; }
}

public class VpnNodeDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("nodeName")]
    public string? NodeName { get; set; }

    [JsonPropertyName("protocol")]
    public string? Protocol { get; set; }

    [JsonPropertyName("privateKey")]
    public string? PrivateKey { get; set; }

    [JsonPropertyName("publicKey")]
    public string? PublicKey { get; set; }

    [JsonPropertyName("endpoint")]
    public string? Endpoint { get; set; }

    [JsonPropertyName("port")]
    public string? Port { get; set; }

    [JsonPropertyName("address")]
    public string? Address { get; set; }

    [JsonPropertyName("dns")]
    public string? Dns { get; set; }

    [JsonPropertyName("allowedIPs")]
    public string? AllowedIPs { get; set; }

    [JsonPropertyName("vpsAddress")]
    public string? VpsAddress { get; set; }

    public WireGuardConfig ToWireGuardConfig()
    {
        int.TryParse(Port, out var port);
        return new WireGuardConfig
        {
            Id = Id,
            Name = NodeName ?? "未知节点",
            PrivateKey = PrivateKey ?? "",
            PublicKey = PublicKey ?? "",
            Endpoint = Endpoint ?? "",
            EndpointPort = port == 0 ? 51820 : port,
            Address = Address ?? "",
            Dns = Dns ?? "8.8.8.8",
            AllowedIPs = AllowedIPs ?? "0.0.0.0/0"
        };
    }
}

public class AppVersionResponse
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("downloadUrl")]
    public string DownloadUrl { get; set; } = "";

    [JsonPropertyName("forceUpdate")]
    public bool ForceUpdate { get; set; }
}

public class PackageDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("packageName")]
    public string? PackageName { get; set; }

    [JsonPropertyName("packageType")]
    public string? PackageType { get; set; }

    [JsonPropertyName("packageDescription")]
    public string? PackageDescription { get; set; }

    [JsonPropertyName("packagePrice")]
    public string? PackagePrice { get; set; }
}

public class AccountDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("accountName")]
    public string? AccountName { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("role")]
    public string? Role { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("registerTime")]
    public DateTime? RegisterTime { get; set; }
}

public class ForgotPasswordRequest
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = "";
}

public class ResetPasswordRequest
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = "";

    [JsonPropertyName("code")]
    public string Code { get; set; } = "";

    [JsonPropertyName("newPassword")]
    public string NewPassword { get; set; } = "";
}

/// <summary>释放槽位请求</summary>
public class ReleaseSlotRequest
{
    [JsonPropertyName("slotId")]
    public string SlotId { get; set; } = "";
}

/// <summary>心跳请求</summary>
public class HeartbeatRequest
{
    [JsonPropertyName("slotId")]
    public string SlotId { get; set; } = "";
}

/// <summary>可用 VPS 节点列表（不涉及槽位分配）</summary>
public class VpsNodeInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("nodeName")]
    public string? NodeName { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("endpoint")]
    public string? Endpoint { get; set; }
}
