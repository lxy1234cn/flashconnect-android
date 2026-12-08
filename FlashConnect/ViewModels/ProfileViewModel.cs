using System.ComponentModel;
using System.Runtime.CompilerServices;
using FlashConnect.Models;
using FlashConnect.Services;

namespace FlashConnect.ViewModels;

public class ProfileViewModel : INotifyPropertyChanged
{
    private readonly ApiClient _api;

    public ProfileViewModel(ApiClient api)
    {
        _api = api;
    }

    private string _accountName = "";
    public string AccountName
    {
        get => _accountName;
        set { _accountName = value; OnPropertyChanged(); }
    }

    private string _email = "";
    public string Email
    {
        get => _email;
        set { _email = value; OnPropertyChanged(); }
    }

    private string _status = "";
    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    private string _packageName = "";
    public string PackageName
    {
        get => _packageName;
        set { _packageName = value; OnPropertyChanged(); }
    }

    private string _expireDate = "";
    public string ExpireDate
    {
        get => _expireDate;
        set { _expireDate = value; OnPropertyChanged(); }
    }

    private string _registerTime = "";
    public string RegisterTime
    {
        get => _registerTime;
        set { _registerTime = value; OnPropertyChanged(); }
    }

    public async Task LoadAsync()
    {
        try
        {
            var profile = await _api.GetProfileAsync();
            if (profile?.Code == 200 && profile.Data != null)
            {
                AccountName = profile.Data.AccountName ?? "未知";
                Email = string.IsNullOrEmpty(profile.Data.Email) ? "未绑定" : profile.Data.Email;
                Status = profile.Data.Status == "active" ? "正常" : "已封禁";
                RegisterTime = profile.Data.RegisterTime?.ToString("yyyy-MM-dd") ?? "未知";
            }

            var sub = await _api.GetSubscriptionAsync();
            if (sub?.Code == 200 && sub.Data != null)
            {
                PackageName = sub.Data.PackageName ?? "暂无套餐";
                ExpireDate = sub.Data.ExpireDate?.ToString("yyyy-MM-dd") ?? "无";
            }
        }
        catch { }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
