using System;
using System.Collections.Generic;
using System.Net;

namespace Game;

public sealed class LanServiceAdvert {
    private static readonly IPEndPoint[] m_none = new IPEndPoint[0];

    public string Name { get; private set; }

    public IReadOnlyList<IPEndPoint> Endpoints { get; private set; }

    public LanServiceAdvert(string name, IReadOnlyList<IPEndPoint> endpoints) {
        Name = name ?? throw new ArgumentNullException("name");
        Endpoints = endpoints ?? m_none;
    }

    public override string ToString() {
        return Name + " (" + Endpoints.Count + " addresses)";
    }
}
