using System;
using System.Net;

namespace Comms.Drt;

internal class MessageSerializer {
    public int GameTypeID { get; }

    public MessageSerializer(int gameTypeID) {
        GameTypeID = gameTypeID;
    }

    private static byte GetMessageId(Message message) {
        if (!(message is ClientCreateGameRequestMessage)) {
            if (!(message is ClientDesyncStateMessage)) {
                if (!(message is ClientDiscoveryRequestMessage)) {
                    if (!(message is ClientGameDescriptionMessage)) {
                        if (!(message is ClientInputMessage)) {
                            if (!(message is ClientJoinGameAcceptedMessage)) {
                                if (!(message is ClientJoinGameRefusedMessage)) {
                                    if (!(message is ClientJoinGameRequestMessage)) {
                                        if (!(message is ClientResourceRequestMessage)) {
                                            if (!(message is ClientStateHashesMessage)) {
                                                if (!(message is ClientStateMessage)) {
                                                    if (!(message is ServerConnectRefusedMessage)) {
                                                        if (!(message is ServerCreateGameAcceptedMessage)) {
                                                            if (!(message is ServerDesyncStateRequestMessage)) {
                                                                if (!(message is ServerDiscoveryResponseMessage)) {
                                                                    if (!(message is ServerGameDescriptionRequestMessage)) {
                                                                        if (!(message is ServerJoinGameAcceptedMessage)) {
                                                                            if (!(message is ServerResourceMessage)) {
                                                                                if (!(message is ServerStateRequestMessage)) {
                                                                                    if (message is ServerTickMessage) {
                                                                                        return 19;
                                                                                    }
                                                                                    throw new Exception("Unrecognized message type.");
                                                                                }
                                                                                return 18;
                                                                            }
                                                                            return 17;
                                                                        }
                                                                        return 16;
                                                                    }
                                                                    return 15;
                                                                }
                                                                return 14;
                                                            }
                                                            return 13;
                                                        }
                                                        return 12;
                                                    }
                                                    return 11;
                                                }
                                                return 10;
                                            }
                                            return 9;
                                        }
                                        return 8;
                                    }
                                    return 7;
                                }
                                return 6;
                            }
                            return 5;
                        }
                        return 4;
                    }
                    return 3;
                }
                return 2;
            }
            return 1;
        }
        return 0;
    }

    private static Message CreateMessage(byte id) {
        return id switch {
            0 => (Message)new ClientCreateGameRequestMessage(),
            1 => new ClientDesyncStateMessage(),
            2 => new ClientDiscoveryRequestMessage(),
            3 => new ClientGameDescriptionMessage(),
            4 => new ClientInputMessage(),
            5 => new ClientJoinGameAcceptedMessage(),
            6 => new ClientJoinGameRefusedMessage(),
            7 => new ClientJoinGameRequestMessage(),
            8 => new ClientResourceRequestMessage(),
            9 => new ClientStateHashesMessage(),
            10 => new ClientStateMessage(),
            11 => new ServerConnectRefusedMessage(),
            12 => new ServerCreateGameAcceptedMessage(),
            13 => new ServerDesyncStateRequestMessage(),
            14 => new ServerDiscoveryResponseMessage(),
            15 => new ServerGameDescriptionRequestMessage(),
            16 => new ServerJoinGameAcceptedMessage(),
            17 => new ServerResourceMessage(),
            18 => new ServerStateRequestMessage(),
            19 => new ServerTickMessage(),
            _ => throw new ProtocolViolationException("Unrecognized Drt message, ignoring."),
        };
    }

    public Message Read(byte[] bytes, IPEndPoint senderAddress) {
        try {
            Reader reader = new Reader(bytes);
            int num = reader.ReadInt32();
            if (num != GameTypeID) {
                throw new ProtocolViolationException($"Message has invalid game type ID 0x{num:X}, expected 0x{GameTypeID:X}.");
            }
            Message message = CreateMessage(reader.ReadByte());
            message.Read(reader);
            return message;
        }
        catch (Exception ex) {
            throw new MalformedMessageException(ex.Message, senderAddress);
        }
    }

    public byte[] Write(Message message) {
        Writer writer = new Writer();
        writer.WriteInt32(GameTypeID);
        writer.WriteByte(GetMessageId(message));
        message.Write(writer);
        return writer.GetBytes();
    }
}
