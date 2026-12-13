using System.Diagnostics;
using Avysen.SampleData;

SampleOptions options;
try
{
    options = SampleOptions.Parse(args);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    Console.Error.WriteLine();
    Console.Error.WriteLine(SampleOptions.Usage);
    return 2;
}

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

var stopwatch = Stopwatch.StartNew();
try
{
    var summary = await SampleData.FillAsync(options, TimeProvider.System.GetUtcNow(), TimeZoneInfo.Local, cancel.Token);
    Console.WriteLine($"Added {summary.Areas} areas, {summary.Tasks} tasks, {summary.Captures} captures and {summary.Pages} pages to {options.DataDirectory} in {stopwatch.Elapsed.TotalSeconds:0.0} s.");
    return 0;
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Stopped. The data directory holds what was written so far.");
    return 1;
}
