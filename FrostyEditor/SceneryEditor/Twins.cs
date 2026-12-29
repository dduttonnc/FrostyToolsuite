using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // only things in a room's fixed group can have a finish, like the clean stone of the walls, but added ones aren't solid there.
    // So a piece with a finish has a twin in the group that is seen, and stays where it is without its look
    public class Twins
    {
        private class Twin
        {
            public object Member;
            public int Instance;
            public Guid Model;
            public Matrix3D Place;
        }

        private class Loose
        {
            public Guid Id;
            public Guid Model;
            public Matrix3D Place;
            public bool IsPlain;
            public Piece Story;
        }

        private readonly RoomFile room;
        private readonly dynamic group;
        private readonly Wiring wiring;
        private readonly Dictionary<Guid, Twin> twins = new Dictionary<Guid, Twin>();

        // the group is null in a few rooms, nothing can have a finish there
        public Twins(RoomFile inRoom, object inGroup, IEnumerable<KeyValuePair<RoomFile, object>> added, Wiring inWiring)
        {
            room = inRoom;
            group = inGroup;
            wiring = inWiring;
            List<Twin> free = inGroup != null ? NewOnes().ToList() : new List<Twin>();
            List<Loose> unseen = free.Count != 0 ? added.Select(p => Unseen(p.Key, p.Value, free)).Where(l => l != null).OrderBy(l => l.IsPlain).ThenBy(l => l.Id).ToList() : new List<Loose>();
            // several can stand in the same place, like a new copy or one that changes at a story step
            foreach (bool isExact in new[] { true, false })
            {
                foreach (Loose piece in unseen.Where(l => !twins.ContainsKey(l.Id)))
                {
                    Twin twin = free.FirstOrDefault(t => IsAt(t, piece.Model, piece.Place) && (!isExact || StoryOf(t).HasSameStory(piece.Story)));
                    if (twin != null && free.Remove(twin))
                        twins[piece.Id] = twin;
                }
            }
        }

        private Loose Unseen(RoomFile layer, object obj, List<Twin> free)
        {
            Guid id = RoomFile.IdOf(obj);
            PointerRef model = Surroundings.IsLoose(obj) ? ((dynamic)obj).Blueprint : new PointerRef();
            if (id == Guid.Empty || model.Type != PointerRefType.External)
                return null;
            Loose piece = new Loose { Id = id, Model = model.External.FileGuid, Place = Surroundings.ToMatrix(((dynamic)obj).BlueprintTransform), Story = new Piece() };
            PointerRef link = layer.LinkTo(obj);
            if (!free.Any(t => IsAt(t, piece.Model, piece.Place)) || !wiring.IsLookOff(link))
                return null;
            piece.IsPlain = !wiring.IsLookFirst(link);
            wiring.Read(link, piece.Story, true);
            return piece;
        }

        // the ones a project added that aren't solid and have a finish
        private IEnumerable<Twin> NewOnes()
        {
            for (int i = Surroundings.OwnMembers(room, group); i < group.MemberDatas.Count; i++)
            {
                dynamic member = group.MemberDatas[i];
                PointerRef type = member.MemberType;
                List<PointerRef> finishes = member.InstanceShaderParams;
                if (type.Type != PointerRefType.External || !IsLookOnly(member))
                    continue;
                for (int n = 0; n < Math.Min(finishes.Count, member.InstanceTransforms.Count); n++)
                {
                    if (finishes[n].Type == PointerRefType.External)
                        yield return new Twin { Member = member, Instance = n, Model = type.External.FileGuid, Place = Surroundings.ToMatrix(member.InstanceTransforms[n]) };
                }
            }
        }

        private static bool IsLookOnly(dynamic member) => (uint)member.PhysicsPartRange.First == uint.MaxValue;

        private static bool IsAt(Twin twin, Guid model, Matrix3D place) => twin.Model == model && IsNear(twin.Place, place);

        private static bool IsNear(Matrix3D a, Matrix3D b)
        {
            return Math.Abs(a.OffsetX - b.OffsetX) + Math.Abs(a.OffsetY - b.OffsetY) + Math.Abs(a.OffsetZ - b.OffsetZ) < 0.001
                && new[] { a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13, a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23, a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33 }.All(d => Math.Abs(d) < 0.0001);
        }

        public bool IsEmpty => twins.Count == 0;
        public bool Has(Guid piece) => twins.ContainsKey(piece);

        public bool IsTwin(int member, int instance) => twins.Count != 0 && twins.Values.Any(t => t.Instance == instance && ReferenceEquals(t.Member, group.MemberDatas[member]));

        // the group compares by what is in it, two can be the same
        private int IndexOf(Twin twin)
        {
            for (int i = group.MemberDatas.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(group.MemberDatas[i], twin.Member))
                    return i;
            }
            throw new PieceException("This room's fixed things were changed in the meantime. Press Refresh to see the room as it is now.");
        }

        // what the twin has for the piece. It also has to come and go together with it
        public void Read(Guid id, Piece piece)
        {
            if (!twins.TryGetValue(id, out Twin twin))
                return;
            piece.Finish = FinishOf(twin.Member, twin.Instance);
            piece.CastsSunShadow = HasShadow(twin);
            if (!StoryOf(twin).HasSameStory(piece))
                piece.Switch = PieceSwitch.Other;
        }

        private static bool HasShadow(Twin twin)
        {
            List<bool> shadows = ((dynamic)twin.Member).InstanceCastSunShadow;
            return twin.Instance >= shadows.Count || shadows[twin.Instance];
        }

        private Piece StoryOf(Twin twin)
        {
            Piece story = new Piece { Member = IndexOf(twin), Instance = twin.Instance };
            wiring.ReadMember(new PointerRef(group), false, story);
            return story;
        }

        public EbxAssetEntry FinishOf(Guid piece) => twins.TryGetValue(piece, out Twin twin) ? FinishOf(twin.Member, twin.Instance) : null;

        public static EbxAssetEntry FinishOf(dynamic member, int instance)
        {
            List<PointerRef> finishes = member.InstanceShaderParams;
            return instance < finishes.Count && finishes[instance].Type == PointerRefType.External ? App.AssetManager.GetEbxEntry(finishes[instance].External.FileGuid) : null;
        }

        // makes the twin like the piece, a new one if it has none
        public void Put(RoomFile layer, object obj, EbxAssetEntry model, Piece values)
        {
            Guid id = RoomFile.IdOf(obj);
            if (twins.TryGetValue(id, out Twin twin) && twin.Model != model.Guid)
                Take(id);
            room.Change();
            if (!twins.TryGetValue(id, out twin))
                twins[id] = twin = Add(model);
            int index = IndexOf(twin), at = twin.Instance;
            if (values.Shown != PieceShown.Always && !Wiring.HasField(index, at))
                throw new PieceException("This room has too many things for the game to switch another one with the clean look. Turn that off for this one, then it works.");
            object place = ((dynamic)twin.Member).InstanceTransforms[at];
            PieceTransform.Copy(((dynamic)obj).BlueprintTransform, place);
            twin.Place = Surroundings.ToMatrix(place);
            SetLook(twin, Models.LinkToRoot(values.Finish), values.CastsSunShadow, Models.HashOf(values.Variation));
            if (!StoryOf(twin).HasSameStory(values))
                wiring.SetMember(layer, new PointerRef(group), index, at, false, values.Shown, values.Step);
            Sort(twin, values);
        }

        private static void SetLook(Twin twin, PointerRef finish, bool hasShadow, uint variation)
        {
            dynamic member = twin.Member;
            member.InstanceShaderParams[twin.Instance] = finish;
            member.InstanceCastSunShadow[twin.Instance] = hasShadow;
            IList variations = member.InstanceObjectVariation;
            while (variations.Count < (variation != 0 || variations.Count != 0 ? (int)member.InstanceCount : 0))
                variations.Add(0u);
            if (variations.Count != 0)
                variations[twin.Instance] = variation;
        }

        // the files don't say which twin is whose. With the same model, place and story they are told apart by their order
        private void Sort(Twin changed, Piece story)
        {
            List<KeyValuePair<Guid, Twin>> same = twins.Where(t => IsAt(t.Value, changed.Model, changed.Place) && StoryOf(t.Value).HasSameStory(story)).OrderBy(t => t.Key).ToList();
            List<Twin> inOrder = same.Select(t => t.Value).OrderBy(IndexOf).ThenBy(t => t.Instance).ToList();
            if (inOrder.SequenceEqual(same.Select(t => t.Value)))
                return;
            List<Action> looks = new List<Action>();
            for (int i = 0; i < same.Count; i++)
            {
                Twin from = same[i].Value, to = inOrder[i];
                PointerRef finish = ((dynamic)from.Member).InstanceShaderParams[from.Instance];
                List<uint> variations = ((dynamic)from.Member).InstanceObjectVariation;
                bool hasShadow = HasShadow(from);
                uint variation = from.Instance < variations.Count ? variations[from.Instance] : 0;
                looks.Add(() => SetLook(to, finish, hasShadow, variation));
                twins[same[i].Key] = to;
            }
            looks.ForEach(l => l());
        }

        private Twin Add(EbxAssetEntry model)
        {
            dynamic member = twins.Values.Where(t => t.Model == model.Guid).Select(t => t.Member).FirstOrDefault(m => Wiring.HasField(0, (int)((dynamic)m).InstanceCount));
            if (member == null)
            {
                member = TypeLibrary.CreateObject("StaticModelGroupMemberData");
                // without physics
                dynamic parts = TypeLibrary.CreateObject("IndexRange"), numbers = TypeLibrary.CreateObject("IndexRange");
                parts.First = parts.Last = numbers.First = numbers.Last = uint.MaxValue;
                member.PhysicsPartRange = parts;
                member.NetworkIdRange = numbers;
                member.PartComponentCount = 1u;
                member.HealthStateEntityManagerId = (uint)group.MemberDatas.Count;
                member.MemberType = Models.LinkToBody(model, out PointerRef mesh);
                member.MeshAsset = mesh;
                group.MemberDatas.Add(member);
            }
            member.InstanceCount = (uint)member.InstanceCount + 1;
            member.InstanceTransforms.Add((dynamic)TypeLibrary.CreateObject("LinearTransform"));
            member.InstanceShaderParams.Add(new PointerRef());
            member.InstanceCastSunShadow.Add(true);
            member.InstanceCastReflection.Add(false);
            member.InstanceIsOccluder.Add(false);
            member.InstanceRadiosityTypeOverride.Add((dynamic)Enum.Parse(((object)member.InstanceRadiosityTypeOverride).GetType().GetGenericArguments()[0], Room.LightOf(false)));
            return new Twin { Member = member, Instance = (int)member.InstanceCount - 1, Model = model.Guid };
        }

        public void SetLight(Guid id, bool isStored)
        {
            if (twins.TryGetValue(id, out Twin twin))
                SetLight(twin.Member, twin.Instance, isStored);
        }

        public void SetLight(int member, int instance, bool isStored) => SetLight(group.MemberDatas[member], instance, isStored);

        private void SetLight(dynamic member, int instance, bool isStored)
        {
            IList lights = member.InstanceRadiosityTypeOverride;
            Type type = lights.GetType().GetGenericArguments()[0];
            object wanted = Enum.Parse(type, Room.LightOf(isStored)), usual = Enum.Parse(type, Room.LightOf(true));
            if ((instance < lights.Count ? lights[instance] : usual).Equals(wanted))
                return;
            room.Change();
            while (lights.Count < (int)member.InstanceCount)
                lights.Add(usual);
            lights[instance] = wanted;
        }

        public void Take(Guid id)
        {
            if (!twins.TryGetValue(id, out Twin twin))
                return;
            twins.Remove(id);
            Take(twin);
        }

        // one that was left behind or made by hand. The game's own and solid ones stay
        public bool IsAlone(int member, int instance) => member >= Surroundings.OwnMembers(room, group) && IsLookOnly(group.MemberDatas[member]) && !IsTwin(member, instance);

        public void Take(int member, int instance) => Take(new Twin { Member = group.MemberDatas[member], Instance = instance });

        private void Take(Twin twin)
        {
            room.Change();
            PointerRef link = new PointerRef(group);
            int index = IndexOf(twin), at = twin.Instance;
            wiring.SetMember(null, link, index, at, false, PieceShown.Always, null);
            dynamic member = twin.Member;
            foreach (IList list in ((object)member).GetType().GetProperties().Where(p => p.Name.StartsWith("Instance")).Select(p => p.GetValue((object)member)).OfType<IList>().Where(l => l.Count > at))
                list.RemoveAt(at);
            member.InstanceCount = (uint)member.InstanceCount - 1;
            foreach (Twin next in twins.Values.Where(t => ReferenceEquals(t.Member, twin.Member) && t.Instance > at))
                next.Instance--;
            bool isEmpty = (uint)member.InstanceCount == 0;
            // the connections count both
            wiring.CloseGap(link, index, at, isEmpty);
            if (!isEmpty)
                return;
            group.MemberDatas.RemoveAt(index);
            for (int i = index; i < group.MemberDatas.Count; i++)
            {
                if ((uint)group.MemberDatas[i].HealthStateEntityManagerId == i + 1)
                    group.MemberDatas[i].HealthStateEntityManagerId = (uint)i;
            }
        }
    }
}
