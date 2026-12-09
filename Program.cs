using System.Text.Json;
using System.Globalization;

try
{
    if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--summary")
        throw new ArgumentException("Usage: dotnet App.dll input.json [--summary]");
    string path = Path.GetFullPath(args[0]);
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    var options = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    object report = Analyze(data.RootElement);
    if (args.Length == 2)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string line in Summary(JsonSerializer.SerializeToElement(report, options)))
            Console.WriteLine(line);
    }
    else
    {
        Console.WriteLine(JsonSerializer.Serialize(report, options));
    }
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static object Analyze(JsonElement input)
{
    JsonElement activityRows = input.GetProperty("activities");
    JsonElement voucherRows = input.GetProperty("vouchers");
    if (activityRows.GetArrayLength() > 200 || voucherRows.GetArrayLength() > 200)
        throw new ArgumentException("Use at most 200 activities and 200 vouchers.");

    var activityIds = new HashSet<string>(StringComparer.Ordinal);
    var activityList = new List<Activity>();
    foreach (JsonElement row in activityRows.EnumerateArray())
    {
        string id = RequiredText(row, "id");
        if (!activityIds.Add(id))
            throw new ArgumentException($"Duplicate activity: {id}.");
        activityList.Add(new Activity(id, ReadDate(row, "date"), RequiredText(row, "category")));
    }
    Activity[] activities = activityList.OrderBy(item => item.Date).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();

    var voucherIds = new HashSet<string>(StringComparer.Ordinal);
    var voucherList = new List<Voucher>();
    foreach (JsonElement row in voucherRows.EnumerateArray())
    {
        string id = RequiredText(row, "id");
        if (!voucherIds.Add(id))
            throw new ArgumentException($"Duplicate voucher: {id}.");
        DateOnly starts = ReadDate(row, "starts");
        DateOnly expires = ReadDate(row, "expires");
        if (expires < starts)
            throw new ArgumentException($"Voucher {id} expires before it starts.");
        var categories = row.GetProperty("categories").EnumerateArray()
            .Select(element => element.GetString()).ToHashSet(StringComparer.Ordinal);
        if (categories.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException($"Voucher {id} needs nonempty category names.");
        int[] eligible = Enumerable.Range(0, activities.Length).Where(index =>
        {
            Activity activity = activities[index];
            return activity.Date >= starts && activity.Date <= expires
                && (categories.Count == 0 || categories.Contains(activity.Category));
        }).ToArray();
        voucherList.Add(new Voucher(id, expires, eligible));
    }
    Voucher[] vouchers = voucherList.OrderBy(item => item.Eligible.Length).ThenBy(item => item.Expires)
        .ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();

    var matches = Enumerable.Repeat(-1, activities.Length).ToArray();
    bool Place(int voucherIndex, bool[] visited)
    {
        // Keep existing assignments when this voucher can use a free activity.
        foreach (int activityIndex in vouchers[voucherIndex].Eligible)
        {
            if (visited[activityIndex] || matches[activityIndex] >= 0)
                continue;
            matches[activityIndex] = voucherIndex;
            return true;
        }
        foreach (int activityIndex in vouchers[voucherIndex].Eligible)
        {
            if (visited[activityIndex])
                continue;
            visited[activityIndex] = true;
            int previous = matches[activityIndex];
            if (!Place(previous, visited))
                continue;
            matches[activityIndex] = voucherIndex;
            return true;
        }
        return false;
    }

    var unused = new List<string>();
    for (int index = 0; index < vouchers.Length; index++)
    {
        if (!Place(index, new bool[activities.Length]))
            unused.Add(vouchers[index].Id);
    }
    var eligibleVoucherCounts = new int[activities.Length];
    foreach (Voucher voucher in vouchers)
        foreach (int index in voucher.Eligible)
            eligibleVoucherCounts[index]++;

    var schedule = activities.Select((activity, index) =>
    {
        Voucher? choice = matches[index] < 0 ? null : vouchers[matches[index]];
        int eligibleVouchers = eligibleVoucherCounts[index];
        string status = choice is not null ? "matched" : eligibleVouchers == 0 ? "ineligible" : "allocated-elsewhere";
        return new { Activity = activity.Id, activity.Date, activity.Category, Voucher = choice?.Id,
            Expires = choice?.Expires, EligibleActivities = choice?.Eligible.Length, EligibleVouchers = eligibleVouchers,
            Status = status };
    }).ToArray();
    return new { Matched = schedule.Count(row => row.Voucher is not null), Schedule = schedule, Unused = unused };
}

static DateOnly ReadDate(JsonElement row, string property)
{
    string text = RequiredText(row, property);
    if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        return date;
    throw new ArgumentException($"Invalid {property} date: {text}. Use YYYY-MM-DD.");
}

static IEnumerable<string> Summary(JsonElement report)
{
    JsonElement schedule = report.GetProperty("schedule");
    yield return $"{report.GetProperty("matched")} of {schedule.GetArrayLength()} activities matched";
    foreach (JsonElement row in schedule.EnumerateArray())
    {
        string? voucher = row.GetProperty("voucher").GetString();
        int eligible = row.GetProperty("eligibleVouchers").GetInt32();
        string outcome = voucher is not null ? $"{voucher} | expires {row.GetProperty("expires")}"
            : eligible == 0 ? "No eligible voucher" : $"All {eligible} eligible vouchers used on other activities";
        yield return $"{row.GetProperty("date")} | {row.GetProperty("activity")} | {outcome}";
    }
    string[] unused = report.GetProperty("unused").EnumerateArray().Select(item => item.ToString()).ToArray();
    if (unused.Length > 0)
        yield return $"Unused vouchers: {string.Join(", ", unused)}";
}

record Activity(string Id, DateOnly Date, string Category);
record Voucher(string Id, DateOnly Expires, int[] Eligible);
