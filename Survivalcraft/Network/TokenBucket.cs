using System;

namespace Game;

public sealed class TokenBucket {
    public readonly double Rate;

    public readonly double Burst;

    public double Tokens { get; private set; }

    public double LastTime { get; private set; }

    public TokenBucket(double rate, double burst, double now) {
        if (rate < 0.0) {
            throw new ArgumentOutOfRangeException("rate");
        }
        if (burst <= 0.0) {
            throw new ArgumentOutOfRangeException("burst");
        }
        Rate = rate;
        Tokens = (Burst = burst);
        LastTime = now;
    }

    public void Refill(double now) {
        if (now > LastTime) {
            Tokens = Math.Min(Burst, Tokens + (now - LastTime) * Rate);
            LastTime = now;
        }
    }

    public bool CanTake(double amount) {
        return amount <= Tokens;
    }

    public void Take(double amount) {
        Tokens -= amount;
    }

    public bool TryTake(double now, double amount) {
        Refill(now);
        if (Tokens < amount) {
            return false;
        }
        Take(amount);
        return true;
    }
}
