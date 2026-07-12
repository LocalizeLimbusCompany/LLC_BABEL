using System;
using System.Threading.Tasks;
using LLC_BABEL.Models;

internal static class CloudFrontLiveSmoke
{
    public static async Task RunAsync()
    {
        CloudFrontOptimizationResult result =
            await CloudFrontOptimizationService.CreateDefault().OptimizeAsync(Console.WriteLine);

        foreach (CloudFrontEndpoint endpoint in CloudFrontEndpoint.All)
        {
            if (!result.Results.TryGetValue(
                endpoint.Domain,
                out CloudFrontSelectionResult? selection))
            {
                throw new InvalidOperationException(
                    $"No live CloudFront result for {endpoint.Domain}");
            }

            Console.WriteLine(
                $"{endpoint.Domain}: {selection.Ip} " +
                $"({selection.MedianLatency.TotalMilliseconds:F0} ms)");
        }
    }
}
