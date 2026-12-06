// Carries the universe seed from the server to every client. Clients build the same system locally.
using Unity.Collections;
using Unity.Netcode;

namespace Starfall.Net
{
    public sealed class UniverseSync : NetworkBehaviour
    {
        public static UniverseSync Instance { get; private set; }
        public NetworkVariable<FixedString64Bytes> Seed = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (!IsServer) StarfallGame.Instance.BuildUniverseForClient(Seed.Value.ToString());
        }
        public override void OnNetworkDespawn() { if (Instance == this) Instance = null; }
    }
}
