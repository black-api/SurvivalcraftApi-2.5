using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Engine;

namespace Game;

internal sealed class LanPendingJoin {
    private int m_answersAtRequest = -1;

    private Action m_join;

    public Func<IReadOnlyList<LocalSubnet>> SubnetsSource = LocalAddresses.GetSubnets;

    public bool HasPending => m_join != null;

    public bool Check(ServerAddress address, Action join, Action<Action> showDenied) {
        Drop();
        if (LanServices.Access == LanAccess.Allowed || address == null || !IsLocal(address.EndPoint)) {
            return true;
        }
        m_join = join;
        Log.Information("Local network access is {0}: the join to {1} waits for it (Net/Session)", LanServices.Access, address.EndPoint);
        if (LanServices.Access == LanAccess.Askable) {
            m_answersAtRequest = LanServices.RequestAnswerCount;
            LanServices.RequestAccess();
        }
        else {
            showDenied(() => {
                if ((object)m_join == join) {
                    m_join = null;
                }
            });
        }
        return false;
    }

    public Action Take(bool ready) {
        if (!HasPending) {
            return null;
        }
        if (LanServices.Access == LanAccess.Allowed) {
            if (!ready) {
                return null;
            }
            Action result = m_join;
            m_join = null;
            return result;
        }
        if (m_answersAtRequest >= 0 && m_answersAtRequest != LanServices.RequestAnswerCount) {
            Log.Information("Local network access not allowed at the prompt: the waiting join dropped (Net/Session)");
            Drop();
        }
        return null;
    }

    public void Drop() {
        m_join = null;
        m_answersAtRequest = -1;
    }

    private bool IsLocal(IPEndPoint endpoint) {
        IReadOnlyList<LocalSubnet> readOnlyList;
        if (endpoint != null) {
            if (LocalAddresses.IsLocalEndpoint(endpoint)) {
                return true;
            }
            try {
                Func<IReadOnlyList<LocalSubnet>> subnetsSource = SubnetsSource;
                if (subnetsSource != null) {
                    readOnlyList = subnetsSource();
                    goto IL_004e;
                }
            }
            catch (Exception) {
            }
        }
        return false;
        IL_004e:
        return readOnlyList?.Any((LocalSubnet s) => s?.Address != null && s.PrefixLength > 0 && !LocalAddresses.IsLinkLocal(s.Address) && LocalAddresses.IsOnSubnet(endpoint.Address, s)) == true;
    }
}
