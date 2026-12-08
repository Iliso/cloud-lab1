using RRC.Abstractions;

namespace RRC.Student;

public sealed class AdaptiveRequestPolicy : IRequestPolicy
{
    private const int Window = 200;               
    private const double SafetyFactor = 2.5;       
    private const double StartTimeoutMs = 1000;       
    private const double MaxTimeoutMs = 30000; 

    private double[] samples = new double[Window]; 
    private int count; 
    private int next; 
    private double grow = 1.0;        
    private int recentTimeouts;     
    private int recentTotal; 

    public TimeSpan GetTimeout(RequestContext context, Random random) 
    {
        double ms = BaseTimeout() * grow;
        ms *= 0.9 + random.NextDouble() * 0.2;       
        return TimeSpan.FromMilliseconds(Math.Clamp(ms, 50, MaxTimeoutMs));  
    }

    public RetryDecision OnResult(RequestObservation observation, Random random) 
    {
        
        recentTotal = Math.Min(recentTotal + 1, 64);
        if (observation.Outcome == RequestOutcome.Timeout) recentTimeouts++;
        if (recentTotal == 64)
        {
            recentTotal = 32; recentTimeouts /= 2;  
        }

        if (observation.Outcome == RequestOutcome.Success)
        {
            samples[next] = observation.Elapsed.TotalMilliseconds;
            next = (next + 1) % Window;
            if (count < Window) count++;
            grow = Math.Max(1.0, grow * 0.995);      
            return RetryDecision.NoRetry();
        }

       
        bool overloaded = recentTotal > 0 && (double)recentTimeouts / recentTotal > 0.15;
        if (overloaded)
        {
            grow = Math.Min(grow * 2, 25);           
            return RetryDecision.NoRetry();
        }

        if (observation.Attempt >= 2) return RetryDecision.NoRetry();

        double delay = Math.Min(BaseTimeout() * grow * 0.5, 2000) * (0.7 + random.NextDouble() * 0.6);
        return RetryDecision.RetryAfter(TimeSpan.FromMilliseconds(delay));
    }

    private double BaseTimeout()
    {
        if (count < 8) return StartTimeoutMs;

        var copy = new double[count];
        Array.Copy(samples, copy, count);
        Array.Sort(copy);
        double p90 = copy[(int)(count * 0.9)];
        return Math.Clamp(p90 * SafetyFactor, 50, MaxTimeoutMs);
    }
}
