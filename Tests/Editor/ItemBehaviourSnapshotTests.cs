using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

namespace UnscriptedEngine.Tests
{
    public class ItemBehaviourSnapshotTests
    {
        [Test]
        public void CompactAndTextSnapshotsRoundTripIntoTheSameValue()
        {
            ItemEquipComponent.BehaviourSnapshot text = new() { Slot = 1, Session = 2, ItemId = "item", State = "on" };
            ItemEquipComponent.BehaviourSnapshot compact = new() { Slot = 1, Session = 2, ItemId = "item" };
            compact.CompactState.Add(uint.MaxValue);
            compact.CompactState.Add(0x80000000);
            compact.CompactState.Add(0);
            compact.CompactState.Add(0x3F800000);

            using FastBufferWriter writer = new(128, Allocator.Temp);
            writer.WriteNetworkSerializable(compact);
            writer.WriteNetworkSerializable(text);
            writer.WriteNetworkSerializable(compact);

            using FastBufferReader reader = new(writer, Allocator.Temp);
            ItemEquipComponent.BehaviourSnapshot result = new() { State = text.State };
            reader.ReadNetworkSerializableInPlace(ref result);
            Assert.That(result.Equals(compact), Is.True);
            Assert.That(result.State.Length, Is.Zero);
            reader.ReadNetworkSerializableInPlace(ref result);
            Assert.That(result.Equals(text), Is.True);
            reader.ReadNetworkSerializableInPlace(ref result);
            Assert.That(result.Equals(compact), Is.True);
            Assert.That(reader.Position, Is.EqualTo(writer.Length));
        }

        [Test]
        public void NetworkVariableRoundTripsFullUtf8StateAndReusesCompactSnapshot()
        {
            string text = new string('\u3042', 1364) + "a";
            ItemEquipComponent.BehaviourSnapshot source = new() { Slot = 2, Session = 3, ItemId = "item", State = text };
            ItemEquipComponent.BehaviourSnapshot destination = new();
            using NetworkVariable<ItemEquipComponent.BehaviourSnapshot> sender = new(source);
            using NetworkVariable<ItemEquipComponent.BehaviourSnapshot> receiver = new(destination);

            using FastBufferWriter writer = new(8192, Allocator.Temp);
            sender.WriteField(writer);
            source.State = string.Empty;
            source.CompactState.Add(1);
            sender.WriteDelta(writer);

            using FastBufferReader reader = new(writer, Allocator.Temp);
            receiver.ReadField(reader);
            Assert.That(receiver.Value, Is.SameAs(destination));
            Assert.That(receiver.Value.State, Is.EqualTo(text));
            receiver.ReadDelta(reader, false);
            Assert.That(receiver.Value, Is.SameAs(destination));
            Assert.That(receiver.Value.State, Is.Empty);
            Assert.That(receiver.Value.Equals(source), Is.True);
        }
    }
}
