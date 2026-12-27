using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Game;

public static class HandshakeValidator {
    public const string DefaultDisplayName = "New player";

    public static HandshakeResult Validate(byte[] wire, HandshakeContext context, out ConnectRequestData request) {
        ArgumentNullException.ThrowIfNull(context, "context");
        int protocolVersion = default;
        try {
            protocolVersion = -1;
            request = ConnectRequestData.Read(wire, out protocolVersion);
        }
        catch (Exception) {
            request = null;
            int reason;
            object detail;
            if (protocolVersion >= 0 && protocolVersion != context.ProtocolVersion && context.State != ServerState.Stopping) {
                reason = 1;
                detail = context.ProtocolVersion.ToString(CultureInfo.InvariantCulture);
            }
            else {
                reason = 0;
                detail = null;
            }
            return HandshakeResult.Refuse((RefuseReason)reason, (string)detail);
        }
        return Validate(request, context);
    }

    public static HandshakeResult Validate(ConnectRequestData request, HandshakeContext context) {
        ArgumentNullException.ThrowIfNull(request, "request");
        ArgumentNullException.ThrowIfNull(context, "context");
        if (context.State != ServerState.Running) {
            return HandshakeResult.Refuse(RefuseReason.ServerStopping);
        }
        if (request.ProtocolVersion == context.ProtocolVersion && NetworkModProfile.Mismatch(request.GameVersion, context.GameVersion)) {
            return HandshakeResult.Refuse(RefuseReason.ContentMismatch, context.GameVersion);
        }
        if (request.ProtocolVersion != context.ProtocolVersion || request.RegistryHash != context.RegistryHash) {
            return HandshakeResult.Refuse(RefuseReason.ProtocolMismatch, context.ProtocolVersion.ToString(CultureInfo.InvariantCulture));
        }
        if (request.SerializationVersion != context.SerializationVersion) {
            return HandshakeResult.Refuse(RefuseReason.SerializationMismatch, context.SerializationVersion);
        }
        if (!(request.InstanceId != context.InstanceId)) {
            byte[] connectNonce = request.ConnectNonce;
            if (connectNonce != null && connectNonce.Length == 16) {
                Func<byte[], bool> isNonceValid = context.IsNonceValid;
                if (isNonceValid != null && isNonceValid(request.ConnectNonce)) {
                    if (!string.IsNullOrEmpty(context.Password)) {
                        if (request.PasswordProof == null || request.PasswordProof.Length == 0) {
                            return HandshakeResult.Refuse(RefuseReason.PasswordRequired);
                        }
                        byte[] b = ConnectNonces.ComputePasswordProof(request.ConnectNonce, context.InstanceId, context.Password);
                        if (!Crypto.FixedTimeEquals(request.PasswordProof, b)) {
                            return HandshakeResult.Refuse(RefuseReason.WrongPassword);
                        }
                    }
                    if (request.PlayerGuid == Guid.Empty) {
                        return HandshakeResult.Refuse(RefuseReason.InvalidRequest);
                    }
                    BanEntry banEntry = context.FindBan?.Invoke(request.PlayerGuid);
                    if (banEntry != null) {
                        return HandshakeResult.Refuse(RefuseReason.Banned, banEntry.GetReasonText(context.UtcNow));
                    }
                    IEnumerable<Guid> hostGuids = context.HostGuids;
                    if (hostGuids != null && hostGuids.Contains(request.PlayerGuid)) {
                        return HandshakeResult.Refuse(RefuseReason.DuplicatePlayer);
                    }
                    string text = AssignName(GetDisplayName(request.PlayerName), context.NamesInUse);
                    if (text == null) {
                        return HandshakeResult.Refuse(RefuseReason.InvalidName);
                    }
                    int viewDistance = request.ViewDistance;
                    if (viewDistance < 32 || viewDistance > 1024 || request.Kind > 1) {
                        return HandshakeResult.Refuse(RefuseReason.InvalidRequest);
                    }
                    if (context.PlayersCount >= context.MaxPlayers) {
                        return HandshakeResult.Refuse(RefuseReason.ServerFull, FormattableString.Invariant($"{context.PlayersCount}/{context.MaxPlayers}"));
                    }
                    return new HandshakeResult {
                        AssignedName = text
                    };
                }
            }
        }
        return HandshakeResult.Refuse(RefuseReason.ServerRestarted);
    }

    public static string GetDisplayName(string name) {
        string text = (name ?? string.Empty).Trim();
        if (!PlayerData.VerifyName(text) || !NameFilter.IsAllowed(text)) {
            return "New player";
        }
        return text;
    }

    public static string AssignName(string name, IEnumerable<string> namesInUse) {
        HashSet<string> hashSet = new HashSet<string>(namesInUse ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        if (!hashSet.Contains(name)) {
            return name;
        }
        for (int i = 2; i <= 99; i++)
        {
            string text = " " + i.ToString(CultureInfo.InvariantCulture);
            string text2 = name[..Math.Min(name.Length, 14 - text.Length)].TrimEnd() + text;
            if (!hashSet.Contains(text2)) {
                return text2;
            }
        }
        return null;
    }
}
