using System.Reflection;
using System.Text.Json;

namespace LubaLinkInspector.Models;

public sealed record ErrorDefinition(string Name, string Recommendation, string Node);

// Literal vendor metadata, in parallel with the existing official descriptions.
// Raw module/level IDs are NOT a confirmed severity label or a hardware diagnosis.
public sealed record MamoSuiteErrorMetadata(
    int Code, string Module, string SubModule, int Level,
    int ShowType, int ShowWork, int ShowTime, string[] ProductKeys,
    string ImplicationEn, string SolutionEn, string ImplicationZh, string SolutionZh)
{
    public bool IsModelScoped => ProductKeys.Length != 0;
    public string Applicability => IsModelScoped
        ? "MODEL-SCOPED · product-key verification required"
        : "PRODUCT SCOPE UNSPECIFIED";
}


public static class ErrorCatalog
{
    private static readonly IReadOnlyDictionary<int, ErrorDefinition> ManualDefinitions =
        new Dictionary<int, ErrorDefinition>
        {
            [111] = new("Перегрев левого переднего колёсного мотора",
                "Дайте мотору остыть; проверьте колесо, редуктор и отсутствие механического сопротивления.", "Колёсные моторы"),
            [131] = new("Перегрев левого заднего колёсного мотора",
                "Дайте мотору остыть; проверьте колесо, редуктор и отсутствие механического сопротивления.", "Колёсные моторы"),
            [313] = new("Перегрузка левого режущего мотора",
                "Очистите левый диск, проверьте свободное вращение и при необходимости увеличьте высоту кошения.", "Режущая система"),
            [314] = new("Заклинивание левого режущего диска",
                "Остановите робот и удалите траву или посторонние предметы из-под левого диска.", "Режущая система"),
            [315] = new("Левый режущий диск не запустился",
                "Проверьте, не заклинил ли левый мотор; после очистки перезапустите робот.", "Режущая система"),
            [316] = new("Перегрев левого режущего мотора",
                "Дайте мотору остыть и проверьте диск на заклинивание или чрезмерную нагрузку.", "Режущая система"),
            [318] = new("Неисправность датчика левого режущего мотора",
                "Перезапустите робот; при повторении проверьте разъём, проводку и моторный модуль.", "Режущая система"),
            [323] = new("Перегрузка правого режущего мотора",
                "Очистите правый диск, проверьте свободное вращение и при необходимости увеличьте высоту кошения.", "Режущая система"),
            [325] = new("Правый режущий диск не запустился",
                "Проверьте, не заклинил ли правый мотор; после очистки перезапустите робот.", "Режущая система"),
            [326] = new("Перегрев правого режущего мотора",
                "Дайте мотору остыть и проверьте диск на заклинивание или чрезмерную нагрузку.", "Режущая система"),
            [328] = new("Неисправность датчика правого режущего мотора",
                "Перезапустите робот; при повторении проверьте разъём, проводку и моторный модуль.", "Режущая система"),
            [1003] = new("Сработал датчик дождя",
                "Продолжите работу после прекращения дождя и высыхания датчика.", "Датчики безопасности"),
            [1004] = new("Сработал датчик наклона",
                "Поставьте робот на ровную поверхность, проверьте, не опрокинут ли он, затем разблокируйте.", "Датчики безопасности"),
            [1005] = new("Низкий уровень заряда батареи",
                "Зарядите робот; незавершённая задача должна возобновиться после зарядки.", "Питание и заряд"),
            [1006] = new("Критически низкий уровень заряда",
                "Немедленно зарядите робот и проверьте, почему он не вернулся на станцию вовремя.", "Питание и заряд"),
            [1008] = new("Робот заблокирован",
                "Разблокируйте робот по подсказкам приложения и проверьте активные защитные датчики.", "Система"),
            [1014] = new("Столкновение переднего бампера при ручном движении",
                "Уберите препятствие и проверьте свободный ход переднего бампера.", "Датчики безопасности"),
            [1026] = new("Остановка и зарядка в нерабочий период",
                "Проверьте расписание: робот возобновит задачу после окончания нерабочего периода.", "Задача"),
            [1028] = new("Ошибка мотор-колеса",
                "Проверьте, не зажато ли колесо травой или мусором, и сравните токи колёсных моторов.", "Колёсные моторы"),
            [1030] = new("Ошибка устранена",
                "Контролируйте дальнейшую работу и повторное появление исходной ошибки.", "Система"),
            [1031] = new("Ошибка устранена — возврат на станцию",
                "Робот продолжил возврат на зарядную станцию; проверьте успешность парковки.", "Питание и заряд"),
            [1068] = new("Камера навигации загрязнена",
                "Очистите объектив камеры мягкой салфеткой.", "Навигация"),
            [1100] = new("Робот вне рабочей зоны или в запретной зоне",
                "Переместите робот в рабочую область и проверьте карту и запретные зоны.", "Навигация"),
            [1105] = new("Нет свободного проезда перед зарядной станцией",
                "Уберите препятствия и скользкие участки; проверьте маршрут и запретные зоны перед станцией.", "Питание и заряд"),
            [1169] = new("Станция перемещена, подъездной канал удалён",
                "Повторно сохраните положение станции и постройте подъездной маршрут.", "Питание и заряд"),
            [1200] = new("Не удалось начать зарядку",
                "Проверьте ИК-сигнал станции, чистоту задних датчиков и зарядных контактов.", "Питание и заряд"),
            [1201] = new("Робот застрял",
                "Освободите робот и проверьте рельеф, колёса и препятствия в месте остановки.", "Движение"),
            [1202] = new("Режущий диск заблокирован",
                "Остановите робот и очистите оба режущих диска от травы и посторонних предметов.", "Режущая система"),
            [1207] = new("Передний бампер срабатывает повторно",
                "Проверьте, не заклинил ли бампер, и очистите его механизм.", "Датчики безопасности"),
            [1214] = new("Подъездной канал к станции заблокирован",
                "Уберите препятствия с маршрута возврата и повторите парковку.", "Питание и заряд"),
            [1217] = new("Сработал бампер",
                "Проверьте препятствие и свободный ход бампера.", "Датчики безопасности"),
            [1223] = new("Сработала защита робота",
                "Проверьте соседние по времени ошибки и состояние защитных датчиков.", "Датчики безопасности"),
            [1300] = new("Низкое качество позиционирования",
                "Переместите робот на открытый участок и дождитесь восстановления RTK/VIO.", "Навигация"),
            [1301] = new("Положение зарядной станции изменилось",
                "Обновите координаты станции и проверьте RTK-фикс на станции.", "Навигация"),
            [1308] = new("Ошибка калибровки или позиционирования",
                "Проверьте соседние события RTK/VIO и выполните повторную калибровку на открытом участке.", "Навигация"),
            [1309] = new("Робот ещё не откалиброван",
                "Поставьте робот на станцию или внутрь рабочей зоны и повторите калибровку.", "Навигация"),
            [1311] = new("Не удалось вернуться на зарядную станцию",
                "Переместите робот в рабочую область, проверьте карту, маршрут и повторите возврат.", "Питание и заряд"),
            [1314] = new("Слабый сигнал позиционирования",
                "Переместите робот на открытый участок или поставьте на станцию перед повторным запуском задачи.", "Навигация"),
            [1425] = new("Ошибка модуля 3D-зрения",
                "Проверьте камеру на загрязнение и перекрытие; при повторении перезапустите робот.", "Навигация"),
            [1551] = new("Потеря связи с RTK-станцией",
                "Проверьте питание и сеть RTK-станции и дождитесь автоматического переподключения.", "Навигация"),
            [2700] = new("Недостаточный заряд для начала работы (<15%)",
                "Зарядите робот и оцените батарею, если напряжение быстро падает под нагрузкой.", "Питание и заряд"),
            [2741] = new("Подъёмный мотор заклинил при подъёме",
                "Очистите подъёмный механизм; проверьте диск, направляющие, ток и достижение заданной высоты.", "Подъём ножей"),
            [2742] = new("Подъёмный мотор заклинил при опускании",
                "Очистите подъёмный механизм; проверьте диск, направляющие, ток и достижение заданной высоты.", "Подъём ножей"),
            [2747] = new("Подъёмный механизм не достиг заданной высоты",
                "Проверьте заклинивание, фактическую высоту, датчик положения и проводку подъёмного мотора.", "Подъём ножей"),
            [2748] = new("Датчик положения подъёмного мотора отключён",
                "Перезапустите робот и проверьте разъём, проводку и датчик угла подъёмного механизма.", "Подъём ножей"),
            [2800] = new("Нажата кнопка STOP",
                "Убедитесь в безопасности, отпустите STOP и разблокируйте робот.", "Датчики безопасности"),
            [2801] = new("Сработал датчик подъёма корпуса",
                "Поставьте робот на ровную поверхность и проверьте датчики подъёма.", "Датчики безопасности"),
            [2804] = new("Задержка управления из-за слабого Bluetooth",
                "Подойдите ближе к роботу и устраните источники радиопомех.", "Связь"),
            [2805] = new("Запланированная задача конфликтует с текущей работой",
                "Увеличьте интервал между задачами, чтобы предыдущая успевала завершиться.", "Задача"),
            [5002] = new("Объектив сильно загрязнён — визуальная навигация отключена",
                "Тщательно очистите объектив и убедитесь, что камера ничем не закрыта.", "Навигация"),
            [7000107] = new("Плохой контакт робота с зарядной станцией",
                "Очистите и осмотрите зарядные контакты робота и станции; проверьте прижим и напряжение станции.", "Питание и заряд")
        };

    private static readonly IReadOnlyDictionary<int, MamoSuiteErrorMetadata> _manufacturerMetadata =
        LoadManufacturerMetadata();
    public static int ManufacturerMetadataCount => _manufacturerMetadata.Count;
    public static MamoSuiteErrorMetadata? GetManufacturerMetadata(int code) =>
        code > 0 && _manufacturerMetadata.TryGetValue(code, out var record) ? record : null;

    private static IReadOnlyDictionary<int, MamoSuiteErrorMetadata> LoadManufacturerMetadata()
    {
        var values = new Dictionary<int, MamoSuiteErrorMetadata>();
        var assembly = Assembly.GetExecutingAssembly();
        const string resource = "LubaLinkInspector.Assets.MamoSuite210ErrorMetadata.jsonl";
        using var stream = assembly.GetManifestResourceStream(resource);
        if (stream is null) return values;
        using var reader = new StreamReader(stream);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            try
            {
                var item = JsonSerializer.Deserialize<MamoSuiteErrorMetadata>(line, options);
                // 0 is an ACK; it is NOT a robot fault. Unmatched original codes stay intact.
                if (item is null || item.Code == 0 || values.ContainsKey(item.Code)) continue;
                values[item.Code] = item;
            }
            catch (JsonException) { /* Corrupt source line cannot invalidate other manufacturer entries. */ }
        }
        return values;
    }

    private static int _officialEntryCount;
    private static readonly IReadOnlyDictionary<int, ErrorDefinition> Definitions = BuildDefinitions();

    public static IReadOnlyDictionary<int, ErrorDefinition> All => Definitions;
    public static int OfficialEntryCount => _officialEntryCount;
    public static bool IsOfficialCatalogLoaded => _officialEntryCount >= 741;

    public static ErrorDefinition Lookup(int code)
    {
        // Signed internal log values and zero/ACK are NOT public error IDs.
        // In particular RAW -125 must never be silently mapped to public +125.
        if (code <= 0)
            return new ErrorDefinition($"RAW internal/status code {code}",
                "Do not map signed firmware values to public AP-COMM or MamoSuite codes without protocol evidence.",
                "Другое");
        return Definitions.TryGetValue(code, out var definition)
            ? definition
            : new ErrorDefinition($"Unknown error {code}",
                "This code is not present in the supplied official database. Correlate its timestamp with robot telemetry and logs.",
                "Другое");
    }

    private static IReadOnlyDictionary<int, ErrorDefinition> BuildDefinitions()
    {
        var result = new Dictionary<int, ErrorDefinition>();
        var assembly = Assembly.GetExecutingAssembly();
        var resourceNames = assembly.GetManifestResourceNames();
        var resourceName = resourceNames.FirstOrDefault(name =>
                               name.Equals("LubaLinkInspector.Assets.ErrorCatalog.en.jsonl",
                                   StringComparison.OrdinalIgnoreCase))
                           ?? resourceNames.FirstOrDefault(name =>
                               name.Contains("ErrorCatalog", StringComparison.OrdinalIgnoreCase) &&
                               name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase));
        if (resourceName is not null)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName);
            using var reader = stream is null ? null : new StreamReader(stream);
            string? line;
            while (reader is not null && (line = reader.ReadLine()) is not null)
            {
                if (line.Contains("\"sentinel\"", StringComparison.Ordinal)) continue;
                try
                {
                    var item = JsonSerializer.Deserialize<OfficialErrorDefinition>(line,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (item is null || item.Code == 0 || string.IsNullOrWhiteSpace(item.Name)) continue;
                    result[Math.Abs(item.Code)] = new ErrorDefinition(item.Name,
                        string.IsNullOrWhiteSpace(item.Recommendation)
                            ? "No recommendation was provided in the official error-code database."
                            : item.Recommendation,
                        InferNode(item.Name));
                }
                catch (JsonException)
                {
                    // Повреждённая строка справочника не блокирует остальные коды.
                }
            }
        }

        // The XLSX is the authoritative source. Do not overwrite its English
        // wording with older hand-written Russian descriptions.
        _officialEntryCount = result.Count;

        // AP-COMM is a complementary service reference; the pre-existing
        // official English catalog always wins when both sources have a code.
        // Preserve the exact supplier wording; do not silently normalize
        // conflicting/blank descriptions or signed internal log codes.
        foreach (var candidate in ApCommErrorCatalogPublicDefinitions())
        {
            if (!result.ContainsKey(candidate.Key))
                result[candidate.Key] = candidate.Value;
        }
        return result;
    }


    private static IReadOnlyDictionary<int, ErrorDefinition> ApCommErrorCatalogPublicDefinitions()
    {
        var output = new Dictionary<int, ErrorDefinition>();
        foreach (var code in ApCommErrorCatalogCodes())
        {
            var entry = ApCommErrorCatalog.GetPublicError(code);
            if (entry is null) continue;
            var source = ApCommErrorCatalog.BestDescriptiveRow(entry);
            if (source is null) continue;
            var recommendation = !string.IsNullOrWhiteSpace(source.Troubleshooting)
                ? source.Troubleshooting
                : "Check the full AP-COMM V251021 service details and model applicability before diagnosing.";
            output[code] = new ErrorDefinition(source.Description!, recommendation, InferNode(source.Description!));
        }
        return output;
    }

    private static IEnumerable<int> ApCommErrorCatalogCodes() => ApCommErrorCatalog.PublicCodes;

    private static string InferNode(string text)
    {
        var value = text.ToLowerInvariant();
        if (value.Contains("lidar") || value.Contains("laser") || value.Contains("point cloud")) return "LiDAR";
        if (value.Contains("lift motor") || value.Contains("cutting height") || value.Contains("height motor")) return "Подъём ножей";
        if (value.Contains("cutting disk") || value.Contains("cutting motor") || value.Contains("blade")) return "Режущая система";
        if (value.Contains("wheel") || value.Contains("hub motor") || value.Contains("traction")) return "Колёсные моторы";
        if (value.Contains("battery") || value.Contains("bms") || value.Contains("charging") ||
            value.Contains("recharge") || value.Contains("station contact")) return "Питание и заряд";
        if (value.Contains("rtk") || value.Contains("position") || value.Contains("gnss") ||
            value.Contains("localization") || value.Contains("navigation")) return "Навигация";
        if (value.Contains("camera") || value.Contains("vision") || value.Contains("vio")) return "Навигация";
        if (value.Contains("bumper") || value.Contains("tilt") || value.Contains("lift sensor") ||
            value.Contains("rain sensor") || value.Contains("stop button")) return "Датчики безопасности";
        if (value.Contains("bluetooth") || value.Contains("wifi") || value.Contains("network")) return "Связь";
        if (value.Contains("task") || value.Contains("schedule")) return "Задача";
        return "Система";
    }

    private static void AddLidarTranslations(IDictionary<int, ErrorDefinition> result)
    {
        result[2000302] = new("Высокая внутренняя температура LiDAR",
            "Остановите нагрузочный тест, дайте LiDAR остыть и проверьте вентиляцию и загрязнение корпуса.", "LiDAR");
        result[2000301] = new("Низкая внутренняя температура LiDAR",
            "Дождитесь нормализации температуры LiDAR перед повторной проверкой.", "LiDAR");
        result[2000303] = new("Нарушение внутренней временной синхронизации LiDAR",
            "Перезапустите робот и проверьте повторяемость ошибки вместе с системным временем и связью.", "LiDAR");
        result[2000304] = new("Задержка передачи данных LiDAR",
            "Проверьте загрузку системы, соединение LiDAR и соседние ошибки платы и навигации.", "LiDAR");
        result[2000305] = new("Сетевая задержка данных LiDAR",
            "Проверьте внутренний канал связи LiDAR и повторяемость задержек под нагрузкой.", "LiDAR");
        result[3000013] = new("Загрязнено окно LiDAR",
            "Аккуратно очистите защитное окно LiDAR и повторите проверку на открытом участке.", "LiDAR");
        result[5501] = new("Неисправность датчика LiDAR",
            "Перезапустите робот; при повторении проверьте разъёмы, питание и сам модуль LiDAR.", "LiDAR");
        result[9004] = new("LiDAR не прошёл аппаратную самопроверку",
            "Проверьте питание и соединение LiDAR; при повторении требуется аппаратная диагностика.", "LiDAR");
        result[6006] = new("Купол LiDAR загрязнён",
            "Очистите купол LiDAR мягкой салфеткой без абразива.", "LiDAR");
        result[2401] = new("Аномалия датчика LiDAR",
            "Проверьте чистоту, питание и соединение LiDAR; затем перезапустите робот.", "LiDAR");
        result[2407] = new("Временная аномалия LiDAR с автовосстановлением",
            "Контролируйте повторяемость; частые случаи требуют проверки питания, температуры и связи LiDAR.", "LiDAR");
    }

    private sealed record OfficialErrorDefinition(int Code, string Name, string Recommendation);
}
