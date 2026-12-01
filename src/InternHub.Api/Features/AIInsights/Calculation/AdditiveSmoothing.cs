namespace InternHub.Api.Features.AIInsights.Calculation;

public static class AdditiveSmoothing
{
    public static double Rate(int missingCount, int totalCount, double alpha)
    {
        // netezire Laplace pe doua clase: lipseste / nu lipseste
        var denominator = totalCount + (2 * alpha);

        if (denominator <= 0)
        {
            return 0;
        }

        return (missingCount + alpha) / denominator;
    }
}
