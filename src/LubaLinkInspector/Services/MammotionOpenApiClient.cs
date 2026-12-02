using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed record MammotionMowerDetails(string Id, string Name, string Nickname, string Model,
    bool Online, string Firmware, string Status, double? BatteryLevel, string Network,
    double? WifiRssi, double? CellularRssi, DateTimeOffset? WarrantyStart, DateTimeOffset? WarrantyEnd,
    double? TotalMileage, string MileageUnit, string? LoraClientNumber)
{
    public string WarrantyText => WarrantyEnd is null ? "Нет данных" : WarrantyEnd.Value.ToLocalTime().ToString("dd.MM.yyyy");

    public string TotalMileageText
    {
        get
        {
            if (TotalMileage is null) return "Нет данных";
            if (MileageUnit.Contains("km", StringComparison.OrdinalIgnoreCase)) return $"{TotalMileage:0.0} км";
            return TotalMileage >= 1000 ? $"{TotalMileage / 1000d:0.0} км" : $"{TotalMileage:0.0} м";
        }
    }

    public string DisplayText =>
        $"Модель: {ValueOrDash(Model)}\nИмя: {ValueOrDash(Name)}\nПрошивка: {ValueOrDash(Firmware)}\n" +
        $"Статус: {ValueOrDash(Status)}\nБатарея: {(BatteryLevel is null ? "—" : $"{BatteryLevel:0.0}%")}\n" +
        $"Сеть: {ValueOrDash(Network)} · Wi‑Fi RSSI {(WifiRssi is null ? "—" : $"{WifiRssi:0.0} dBm")} · " +
        $"4G RSSI {(CellularRssi is null ? "—" : $"{CellularRssi:0.0} dBm")}\n" +
        $"Гарантия до: {WarrantyText}\nTotal Mileage: {TotalMileageText}";

    private static string ValueOrDash(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
}

public sealed record MammotionRemoteRobotProfile(
    string DeviceName,
    IReadOnlyDictionary<string, string> Values);

public sealed record MamoSuiteEndpointProbeResult(
    string Path,
    DateTimeOffset Time,
    string RawJson);

/// <summary>
/// Авторизация и чтение карточки текущего устройства через after-sale контур Mammotion Kit.
/// Запросы выполняются только для точного BLE-имени подключённого робота.
/// </summary>
public sealed class MammotionServiceClient : IDisposable
{
    public const string AuthenticationRequiredMessage =
        "ТРЕБУЕТСЯ АВТОРИЗАЦИЯ MAMMOTION. Выполните вход в Mammotion Service и повторите запрос.";

    private static readonly object SharedAuthenticationSync = new();
    private static string? _sharedAccessToken;
    private static string? _sharedUsername;
    private static string? _sharedPassword;
    private static DateTimeOffset _sharedExpiresAt;
    private static readonly ConcurrentDictionary<string, MammotionRemoteRobotProfile> RemoteProfileCache =
        new(StringComparer.OrdinalIgnoreCase);

    private const string AuthBase = "https://api-ex-user.cloud-cn.mammotion.com";
    private const string ServiceBase = "https://api-asp.mammotion.com";
    private const string TokenPath = "/oauth2/token";
    private const string DeviceDetailPath = "/aftersale/repair-tools/device/detail";
    private const string CloudErrorReportPath = "/aftersale/repair-tools/report";
    private const string DeviceIdentityPath = "/aftersale/repair-tools/device/identity";
    private const string DeviceWarrantyPath = "/aftersale/repair-tools/device/warranty";
    private const string DeviceActiveTimePath = "/aftersale/repair-tools/device/active-time";
    private const string DeviceBindStatusPath = "/aftersale/repair-tools/device/bind-status";
    private const string DeviceTestResultPath = "/device-test-result";
    private const string AllVersionPath = "/after-sale-tools/all-version";
    private const string VersionCheckPath = "/after-sale-tools/devices/version/check";
    private const string VersionHistoryPath = "/product/version/history";
    private const string RepairListPath = "/list";
    private const string ReportPagePath = "/page";

    // Идентификаторы официального PC service client. Пароль пользователя сюда не попадает.
    private const string ServiceClientId = "aftersaler-repair-pc";
    private const string ServiceClientSecret = "stufNGSWCCaxVmXnQZcw";
    private const string HmacAppKey = "asp-web-server";
    private const string HmacSecret = "7JOafRK0ToQyTbgOHIykFmsVAPvWGYvj";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly SemaphoreSlim _authenticationGate = new(1, 1);
    private string? _accessToken;
    private string? _username;
    private string? _password;
    private DateTimeOffset _expiresAt;

    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _expiresAt;

    public MammotionServiceClient() => TryAdoptSharedAuthentication();

    public bool TryGetCachedRemoteRobotProfile(string exactDeviceName, out MammotionRemoteRobotProfile profile)
    {
        var key = NormalizeDeviceName(exactDeviceName);
        if (RemoteProfileCache.TryGetValue(key, out var cached))
        {
            profile = cached;
            return true;
        }
        profile = null!;
        return false;
    }

    public string DiagnosticLogPath { get; } = Path.Combine(
        AppPaths.Root, "Diagnostics", "mammotion-service-errors.log");

    public async Task AuthenticateAsync(string username, string password, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Укажите логин и пароль сервисной учётной записи Mammotion.");

        await _authenticationGate.WaitAsync(token);
        try
        {
            var normalizedUsername = username.Trim();
            using var request = new HttpRequestMessage(HttpMethod.Post, AuthBase + TokenPath)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = ServiceClientId,
                    ["client_secret"] = ServiceClientSecret,
                    ["grant_type"] = "password",
                    ["password"] = password,
                    ["username"] = normalizedUsername
                })
            };
            using var response = await _http.SendAsync(request, token);
            using var document = await ReadJsonAsync(response, "Сервисный вход", token);
            var root = document.RootElement;
            if (!response.IsSuccessStatusCode || !IsSuccessful(root))
                throw new InvalidOperationException(BuildServerError("Сервисный вход", response.StatusCode, root));

            _accessToken = FindText(root, "access_token", "accessToken", "token");
            if (string.IsNullOrWhiteSpace(_accessToken))
                throw new InvalidOperationException("Сервис Mammotion не вернул access token. Проверьте логин, пароль и доступ этой учётной записи к Mammotion Kit.");

            var expires = FindNumber(root, "expires_in", "expiresIn", "expireIn") ?? 86_400;
            _expiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expires - 60));
            _username = normalizedUsername;
            _password = password;
            PublishSharedAuthentication();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await WriteSafeDiagnosticAsync("Сервисный вход", error.Message, token);
            throw;
        }
        finally
        {
            _authenticationGate.Release();
        }
    }

    public async Task<MammotionMowerDetails> GetMowerAsync(string exactDeviceName, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(exactDeviceName))
            throw new InvalidOperationException("BLE-имя подключённого робота пока не определено.");

        var deviceName = exactDeviceName.Trim();
        var body = new Dictionary<string, object?> { ["deviceName"] = deviceName };
        using var detail = await SendServiceRequestAsync(DeviceDetailPath, body, token);
        using var identity = await TryServiceRequestAsync(DeviceIdentityPath, body, token);
        using var warranty = await TryServiceRequestAsync(DeviceWarrantyPath, body, token);

        var roots = new[] { detail.RootElement, identity?.RootElement ?? default, warranty?.RootElement ?? default };
        var returnedName = FindFirstText(roots, "deviceName", "device_name", "name", "deviceNo", "deviceNumber") ?? deviceName;
        if (!DeviceNamesMatch(returnedName, deviceName))
            throw new InvalidOperationException($"Сервер вернул сведения другого робота ({returnedName}); ожидался {deviceName}. Данные не применены.");

        // productModelName is the user-facing field used by Mammotion Kit. productName
        // may contain an internal Chinese development suffix and must only be fallback.
        var preferredProductModelName = ResolveProductModelName(roots);
        var model = RobotProfileCatalog.SelectBestProductName(
            roots.SelectMany(root => new[]
            {
                preferredProductModelName,
                FindText(root, "productModel"),
                FindText(root, "modelName"),
                FindText(root, "deviceModel"),
                FindText(root, "model"),
                FindText(root, "deviceTypeName"),
                FindText(root, "productName")
            })) ?? string.Empty;
        var firmware = FindFirstText(roots, "firmwareVersion", "firmware", "version", "deviceVersion") ?? string.Empty;
        var status = FindFirstText(roots, "status", "onlineStatus", "iotStatus", "state") ?? string.Empty;
        var nickname = FindFirstText(roots, "nickname", "deviceNickname", "alias") ?? string.Empty;
        var network = FindFirstText(roots, "usedNetwork", "network", "networkType", "connectType") ?? string.Empty;
        network = network switch { "1" => "Wi‑Fi", "2" => "4G", _ => network };

        return new MammotionMowerDetails(
            FindFirstText(roots, "id", "deviceId", "device_id", "sn", "serialNumber") ?? deviceName,
            returnedName,
            nickname,
            model,
            ParseOnline(FindFirstText(roots, "online", "onlineStatus", "iotStatus", "status")),
            firmware,
            status,
            FindFirstNumber(roots, "batteryLevel", "soc", "batteryPercent"),
            network,
            FindFirstNumber(roots, "wifiRssi", "wifiRSSI", "wifiSignal"),
            FindFirstNumber(roots, "cellularRssi", "cellularRSSI", "rssi4g", "signal4g"),
            FindFirstDate(roots, "startTime", "warrantyStart", "warrantyStartDate", "effectiveTime"),
            FindFirstDate(roots, "endTime", "warrantyEnd", "warrantyEndDate", "warrantyExpireDate", "warrantyExpirationDate"),
            FindFirstNumber(roots, "totalMileage", "total_mileage", "mileage", "totalDistance", "total_distance"),
            FindFirstText(roots, "mileageUnit", "distanceUnit") ?? "km",
            FindFirstText(roots, "loraClientNumber", "loraNumber", "loraNo", "rtkLoraNumber", "rtkLora", "lora_client_number"));
    }

    public async Task<MammotionRemoteRobotProfile> GetRemoteRobotProfileAsync(string exactDeviceName,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(exactDeviceName))
            throw new InvalidOperationException("Введите Device Name робота.");
        var deviceName = exactDeviceName.Trim();
        var body = new Dictionary<string, object?> { ["deviceName"] = deviceName };
        using var detail = await SendServiceRequestAsync(DeviceDetailPath, body, token);
        var returnedName = FindText(detail.RootElement, "deviceName", "device_name") ?? deviceName;
        if (!DeviceNamesMatch(returnedName, deviceName))
            throw new InvalidOperationException($"Сервер вернул другого робота ({returnedName}); ожидался {deviceName}.");

        using var identity = await TryServiceRequestAsync(DeviceIdentityPath, body, token);
        using var warranty = await TryServiceRequestAsync(DeviceWarrantyPath, body, token);
        using var activeTime = await TryServiceRequestAsync(DeviceActiveTimePath, body, token);
        using var bindStatus = await TryServiceRequestAsync(DeviceBindStatusPath, body, token);
        var roots = new[] { detail.RootElement, identity?.RootElement ?? default,
            warranty?.RootElement ?? default, activeTime?.RootElement ?? default,
            bindStatus?.RootElement ?? default };
        var warrantyRoots = new[] { warranty?.RootElement ?? default };
        var activeRoots = new[] { activeTime?.RootElement ?? default };
        var bindRoots = new[] { bindStatus?.RootElement ?? default };
        var preferredProductModelName = ResolveProductModelName(roots);
        var rawModel = RobotProfileCatalog.SelectBestProductName(
            roots.SelectMany(root => new[]
            {
                preferredProductModelName,
                FindText(root, "productModel"),
                FindText(root, "modelName"),
                FindText(root, "deviceModel"),
                FindText(root, "model"),
                FindText(root, "deviceTypeName"),
                FindText(root, "productName")
            }));
        var start = FindFirstDate(warrantyRoots, "startTime", "warrantyStart", "warrantyStartDate",
            "effectiveTime", "effectiveStartTime");
        var end = FindFirstDate(warrantyRoots, "endTime", "warrantyEnd", "warrantyEndDate",
            "warrantyExpireDate", "warrantyExpirationDate", "effectiveEndTime");
        var today = DateTime.Today;
        var daysRemaining = end is null ? (int?)null : (end.Value.LocalDateTime.Date - today).Days;
        var warrantyStatus = daysRemaining switch
        {
            null => "НЕТ ДАННЫХ",
            >= 0 => "ДЕЙСТВУЕТ",
            _ => "ИСТЕКЛА"
        };

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Device Name"] = returnedName,
            ["Device SN"] = FindFirstText(roots, "deviceSn", "deviceSN", "sn", "serialNumber",
                "deviceSerialNumber") ?? "—",
            ["Product Model Name"] = RobotProfileCatalog.NormalizeProductName(rawModel) ?? "—",
            ["Device Version"] = FindFirstText(roots, "deviceVersion", "firmwareVersion", "firmware",
                "version") ?? "—",
            ["Region Spec"] = FindFirstText(roots, "regionSpec", "regionSpecification", "region_spec",
                "productRegionSpec", "region") ?? "—",
            ["Гарантия · Start Date"] = start?.ToLocalTime().ToString("dd.MM.yyyy") ?? "—",
            ["Гарантия · End Date"] = end?.ToLocalTime().ToString("dd.MM.yyyy") ?? "—",
            ["Гарантия · Количество дней осталось до конца"] = daysRemaining?.ToString(CultureInfo.InvariantCulture) ?? "—",
            ["Гарантия · Статус"] = warrantyStatus,
            ["MamoSuite · Activation Time"] =
                FindFirstDate(activeRoots, "activeTime", "activationTime", "activateTime", "time")?.ToLocalTime()
                    .ToString("dd.MM.yyyy HH:mm") ??
                FindFirstText(activeRoots, "activeTime", "activationTime", "activateTime", "time") ?? "—",
            ["MamoSuite · Bind Status"] =
                FindFirstText(bindRoots, "bindStatus", "status", "bindState", "bound", "isBind") ?? "—"
        };
        var profile = new MammotionRemoteRobotProfile(deviceName, values);
        RemoteProfileCache[NormalizeDeviceName(deviceName)] = profile;
        return profile;
    }

    /// <summary>
    /// Mammotion Kit Device Info > Error Code > Inquiry.
    /// Read-only POST verified in the archived Kit; does not require local BLE.
    /// Never use the generic endpoint probe for /report, since that path
    /// is intentionally catalog-only in the broad MamoSuite endpoint list.
    /// </summary>
    public async Task<MammotionCloudErrorHistory> GetCloudErrorHistoryAsync(
        string exactDeviceName, CancellationToken token = default)
    {
        var deviceName = exactDeviceName?.Trim() ?? "";
        if (deviceName.Length is < 5 or > 64 ||
            !deviceName.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
            throw new ArgumentException("Device Name: ожидается имя робота (например Luba-VSQ8RAPK).",
                nameof(exactDeviceName));

        var body = new Dictionary<string, object?> { ["deviceName"] = deviceName };
        using var document = await SendServiceRequestAsync(CloudErrorReportPath, body, token);
        return MammotionCloudErrorHistoryParser.Parse(deviceName, document.RootElement);
    }

    public async Task<MamoSuiteEndpointProbeResult> ProbeMamoSuiteReadEndpointAsync(
        string exactDeviceName, string path, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(exactDeviceName))
            throw new InvalidOperationException("Device Name робота не определён.");
        var endpoint = MamoSuite210Catalog.AfterSaleEndpoints.FirstOrDefault(item =>
            item.Name.Equals(path, StringComparison.OrdinalIgnoreCase)) ??
            throw new InvalidOperationException("Endpoint отсутствует в каталоге MamoSuite 2.10.1.0.");
        if (!endpoint.Status.Equals("READ PROBE", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Этот endpoint оставлен CATALOG ONLY: Service Lab не вызывает потенциально изменяющие серверные операции.");

        var body = new Dictionary<string, object?> { ["deviceName"] = exactDeviceName.Trim() };
        using var document = await SendServiceRequestAsync(path, body, token);
        return new MamoSuiteEndpointProbeResult(path, DateTimeOffset.Now,
            document.RootElement.GetRawText());
    }

    private async Task<JsonDocument> SendServiceRequestAsync(string path, IReadOnlyDictionary<string, object?> body,
        CancellationToken token, bool allowRetry = true)
    {
        await EnsureAuthenticatedAsync(token);
        var json = JsonSerializer.Serialize(body);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var canonicalJson = CanonicalizeJson(json);
        var signatureSource = HmacAppKey + timestamp + path + (canonicalJson == "{}" ? string.Empty : canonicalJson);
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(HmacSecret), Encoding.UTF8.GetBytes(signatureSource))).ToLowerInvariant();

        using var request = new HttpRequestMessage(HttpMethod.Post, ServiceBase + path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        request.Headers.TryAddWithoutValidation("Project-Code", "AFTERSALE-REPAIR");
        request.Headers.TryAddWithoutValidation("Ma-Timestamp", timestamp);
        request.Headers.TryAddWithoutValidation("Ma-Signature", signature);
        request.Headers.TryAddWithoutValidation("Ma-App-Key", HmacAppKey);

        using var response = await _http.SendAsync(request, token);

        // Handle HTTP auth failures before JSON parsing: some Mammotion gateways return
        // an empty/plain-text 401 body. Those responses must still trigger the same
        // one-time re-login path instead of leaking a raw endpoint/non-JSON error to UI.
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            await WriteSafeDiagnosticAsync(path, $"HTTP {(int)response.StatusCode}: authentication rejected", token);
            if (allowRetry)
            {
                InvalidateAccessToken();
                await EnsureAuthenticatedAsync(token);
                return await SendServiceRequestAsync(path, body, token, false);
            }
            throw new InvalidOperationException(AuthenticationRequiredMessage);
        }

        var document = await ReadJsonAsync(response, path, token);

        if (IsAuthenticationFailure(response.StatusCode, document.RootElement))
        {
            var diagnostic = BuildServerError(path, response.StatusCode, document.RootElement);
            await WriteSafeDiagnosticAsync(path, diagnostic, token);
            document.Dispose();

            if (allowRetry)
            {
                InvalidateAccessToken();
                await EnsureAuthenticatedAsync(token);
                return await SendServiceRequestAsync(path, body, token, false);
            }

            throw new InvalidOperationException(AuthenticationRequiredMessage);
        }

        if (!response.IsSuccessStatusCode || !IsSuccessful(document.RootElement))
        {
            var message = BuildServerError(path, response.StatusCode, document.RootElement);
            document.Dispose();
            await WriteSafeDiagnosticAsync(path, message, token);
            throw new InvalidOperationException(message);
        }
        return document;
    }

    private async Task<JsonDocument?> TryServiceRequestAsync(string path, IReadOnlyDictionary<string, object?> body,
        CancellationToken token)
    {
        try { return await SendServiceRequestAsync(path, body, token); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await WriteSafeDiagnosticAsync(path, error.Message, token);
            return null;
        }
    }

    private async Task<JsonDocument?> TryServiceGetAsync(string path, CancellationToken token)
    {
        try
        {
            await EnsureAuthenticatedAsync(token);
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            var signatureSource = HmacAppKey + timestamp + path;
            var signature = Convert.ToHexString(HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(HmacSecret), Encoding.UTF8.GetBytes(signatureSource))).ToLowerInvariant();
            using var request = new HttpRequestMessage(HttpMethod.Get, ServiceBase + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            request.Headers.TryAddWithoutValidation("Project-Code", "AFTERSALE-REPAIR");
            request.Headers.TryAddWithoutValidation("Ma-Timestamp", timestamp);
            request.Headers.TryAddWithoutValidation("Ma-Signature", signature);
            request.Headers.TryAddWithoutValidation("Ma-App-Key", HmacAppKey);
            using var response = await _http.SendAsync(request, token);
            var document = await ReadJsonAsync(response, path, token);
            if (!response.IsSuccessStatusCode || !IsSuccessful(document.RootElement))
            {
                document.Dispose();
                return null;
            }
            return document;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await WriteSafeDiagnosticAsync(path, error.Message, token);
            return null;
        }
    }

    private static IReadOnlyDictionary<string, string> FlattenDocuments(
        params (string Prefix, JsonDocument? Document)[] documents)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (prefix, document) in documents)
        {
            if (document is null) continue;
            FlattenJson(document.RootElement, prefix, result, 0);
        }
        if (result.Count == 0) result["Статус"] = "Сервер не вернул данные для этого раздела";
        return result;
    }

    private static void FlattenJson(JsonElement element, string path, IDictionary<string, string> result, int depth)
    {
        if (depth > 8 || result.Count >= 500) return;
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                    FlattenJson(property.Value, $"{path} · {property.Name}", result, depth + 1);
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                    FlattenJson(item, $"{path} [{++index}]", result, depth + 1);
                if (index == 0) result[path] = "—";
                break;
            case JsonValueKind.String:
                result[path] = element.GetString() ?? "—";
                break;
            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                result[path] = element.ToString();
                break;
            case JsonValueKind.Null:
                result[path] = "—";
                break;
        }
    }

    private async Task EnsureAuthenticatedAsync(CancellationToken token)
    {
        if (IsAuthenticated) return;
        TryAdoptSharedAuthentication();
        if (IsAuthenticated) return;
        if (string.IsNullOrWhiteSpace(_username) || string.IsNullOrWhiteSpace(_password))
            throw new InvalidOperationException(AuthenticationRequiredMessage);
        await AuthenticateAsync(_username, _password, token);
    }

    private void TryAdoptSharedAuthentication()
    {
        lock (SharedAuthenticationSync)
        {
            if (string.IsNullOrWhiteSpace(_sharedUsername) || string.IsNullOrWhiteSpace(_sharedPassword)) return;
            _username ??= _sharedUsername;
            _password ??= _sharedPassword;
            if (!string.IsNullOrWhiteSpace(_sharedAccessToken) && DateTimeOffset.UtcNow < _sharedExpiresAt)
            {
                _accessToken = _sharedAccessToken;
                _expiresAt = _sharedExpiresAt;
            }
        }
    }

    private void PublishSharedAuthentication()
    {
        lock (SharedAuthenticationSync)
        {
            _sharedAccessToken = _accessToken;
            _sharedUsername = _username;
            _sharedPassword = _password;
            _sharedExpiresAt = _expiresAt;
        }
    }

    private void InvalidateAccessToken()
    {
        _accessToken = null;
        _expiresAt = default;
        lock (SharedAuthenticationSync)
        {
            _sharedAccessToken = null;
            _sharedExpiresAt = default;
            // Keep the shared credentials so the one allowed retry can perform a fresh login.
        }
    }

    private static bool IsAuthenticationFailure(HttpStatusCode status, JsonElement root)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return true;
        var code = FindEnvelopeText(root, "code", "status") ?? string.Empty;
        if (code is "401" or "403" or "100401" or "100403") return true;
        var message = FindEnvelopeText(root, "msg", "message", "error_description", "error") ?? string.Empty;
        return message.Contains("authentication", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("unauthorized", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("access token", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("login", StringComparison.OrdinalIgnoreCase) &&
               message.Contains("required", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, string operation, CancellationToken token)
    {
        var text = await response.Content.ReadAsStringAsync(token);
        try { return JsonDocument.Parse(text); }
        catch (JsonException)
        {
            throw new InvalidOperationException($"{operation}: сервер вернул не JSON (HTTP {(int)response.StatusCode}).");
        }
    }

    private static bool IsSuccessful(JsonElement root)
    {
        // Error-history rows also contain `code`. Only the top-level server
        // envelope code determines success, independent of JSON key order.
        var codeText = FindEnvelopeText(root, "code");
        if (string.IsNullOrWhiteSpace(codeText)) return true;
        return codeText is "0" or "200" or "SUCCESS" || codeText.Equals("ok", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildServerError(string operation, HttpStatusCode status, JsonElement root)
    {
        var code = FindEnvelopeText(root, "code") ?? ((int)status).ToString(CultureInfo.InvariantCulture);
        var message = FindEnvelopeText(root, "msg", "message", "error_description", "error") ?? "ошибка сервера";
        return $"{operation}: code={Limit(code, 40)} · {Limit(message, 300)}";
    }

    private static string CanonicalizeJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) WriteCanonical(writer, document.RootElement);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                { writer.WritePropertyName(property.Name); WriteCanonical(writer, property.Value); }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default: element.WriteTo(writer); break;
        }
    }

    private static bool DeviceNamesMatch(string left, string right) => NormalizeDeviceName(left) == NormalizeDeviceName(right);
    private static string NormalizeDeviceName(string value) => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static bool ParseOnline(string? value) => value is not null &&
        (value.Equals("online", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
         value.Equals("connected", StringComparison.OrdinalIgnoreCase) || value == "1");

    private static string? ResolveProductModelName(IEnumerable<JsonElement> roots)
    {
        var baseModel = FindFirstText(roots, "productModelName", "productModel", "modelName", "deviceModel", "model", "deviceTypeName", "productName");
        var workingArea = FindFirstText(roots,
            "maxWorkingArea", "maxWorkArea", "maximumWorkingArea", "workingArea", "workArea",
            "maxArea", "areaSize", "area", "productArea", "cuttingArea", "maxSize", "working_size",
            "max_working_area", "max_work_area", "maximum_working_area");

        // Mammotion responses may expose the product as only "LUBA 2X" and put
        // the capacity in a separate numeric field. Preserve the explicit model
        // name while adding the capacity suffix used by the service UI.
        if (!string.IsNullOrWhiteSpace(baseModel) &&
            !baseModel.Contains("3000", StringComparison.OrdinalIgnoreCase) &&
            !baseModel.Contains("5000", StringComparison.OrdinalIgnoreCase) &&
            !baseModel.Contains("10000", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(workingArea))
        {
            var digits = new string(workingArea.Where(char.IsDigit).ToArray());
            if (digits is "3000" or "5000" or "10000")
                return $"{baseModel.Trim()} {digits}";
        }
        return baseModel;
    }

    private static string? FindFirstText(IEnumerable<JsonElement> roots, params string[] names)
    {
        // Resolve the most specific field first.  A service response can contain
        // unrelated nested `name` properties (owner, model, etc.); those must not
        // win over the exact deviceName used to bind the response to BLE.
        foreach (var name in names)
            foreach (var root in roots)
                if (root.ValueKind is JsonValueKind.Object or JsonValueKind.Array &&
                    FindText(root, name) is { Length: > 0 } value)
                    return value;
        return null;
    }

    private static string? FindEnvelopeText(JsonElement root, params string[] names)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        foreach (var name in names)
            foreach (var property in root.EnumerateObject())
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number or
                        JsonValueKind.True or JsonValueKind.False)
                    return property.Value.ToString();
        return null;
    }

    private static string? FindText(JsonElement root, params string[] names)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (names.Any(name => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) &&
                    property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
                    return property.Value.ToString();
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array &&
                    FindText(property.Value, names) is { Length: > 0 } nested) return nested;
            }
        }
        else if (root.ValueKind == JsonValueKind.Array)
            foreach (var item in root.EnumerateArray())
                if (FindText(item, names) is { Length: > 0 } nested) return nested;
        return null;
    }

    private static double? FindFirstNumber(IEnumerable<JsonElement> roots, params string[] names)
    {
        var value = FindFirstText(roots, names);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private static DateTimeOffset? FindFirstDate(IEnumerable<JsonElement> roots, params string[] names)
    {
        var value = FindFirstText(roots, names);
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)) return date;
        if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix)) return null;
        try { return unix > 10_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(unix) : DateTimeOffset.FromUnixTimeSeconds(unix); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static double? FindNumber(JsonElement root, params string[] names)
    {
        var value = FindText(root, names);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private async Task WriteSafeDiagnosticAsync(string operation, string message, CancellationToken token)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DiagnosticLogPath)!);
            var safe = message;
            if (!string.IsNullOrEmpty(_username)) safe = safe.Replace(_username, "<логин>", StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(_password)) safe = safe.Replace(_password, "<пароль>", StringComparison.Ordinal);
            await File.AppendAllTextAsync(DiagnosticLogPath,
                $"[{DateTimeOffset.Now:O}] {operation} · {Limit(safe, 800)}{Environment.NewLine}", Encoding.UTF8, token);
        }
        catch { }
    }

    private static string Limit(string value, int maximum) => value.Length <= maximum ? value : value[..maximum] + "…";

    public void ForgetAuthentication()
    {
        _accessToken = null;
        _username = null;
        _password = null;
        _expiresAt = default;
        lock (SharedAuthenticationSync)
        {
            _sharedAccessToken = null;
            _sharedUsername = null;
            _sharedPassword = null;
            _sharedExpiresAt = default;
        }
    }

    public void Dispose()
    {
        // Closing one robot tab must not sign every other workspace out of the shared
        // Mammotion service session. Explicit "delete credentials" still calls
        // ForgetAuthentication() and clears the shared session.
        _accessToken = null;
        _username = null;
        _password = null;
        _expiresAt = default;
        _authenticationGate.Dispose();
        _http.Dispose();
    }
}
