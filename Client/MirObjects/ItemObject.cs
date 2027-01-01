using Client.MirGraphics;
using Client.MirScenes;
using S = ServerPackets;
using System.Text.RegularExpressions;

namespace Client.MirObjects
{
    public class ItemObject : MapObject
    {
        public override ObjectType Race{
            get { return ObjectType.Item; }
        }

        public override bool Blocking
        {
            get { return false; }
        }

        public Size Size;
#if PORTABLE
        private bool fallback;
        private bool currency;
        private ItemType? kind;
        private string caption;

        private void PrepareFallback(bool gold)
        {
            fallback = Size.IsEmpty;
            if (!fallback) return;
            currency = gold;
            Size = new Size(26, 24);
            caption = GroundDropArt.ItemName(Name);
            // A floor packet contains a sprite ID, not an item index. Use known item info
            // for the placeholder shape only when both name and appearance agree.
            if (!gold) kind = GameScene.ItemInfoList.Find(i => i.Image == DrawFrame &&
                (Name == i.FriendlyName || Name.StartsWith(i.FriendlyName + " (", StringComparison.Ordinal)))?.Type;
        }

        private void DrawCaption(int? offset)
        {
            string label = GroundDropArt.Caption(this, caption, offset);
            if (label == null) return;
            Color color = currency ? Color.Wheat : NameColour.A == 0 ? Color.White : NameColour;
            NameLabel = GetOrCreateLabel(label, color, Color.Transparent, false, true);
            GroundDropArt.LabelDrop(this, offset);
        }
#endif


        public ItemObject(uint objectID) : base(objectID)
        {
        }


        public void Load(S.ObjectItem info)
        {
            Name = info.Name;
            NameColour = info.NameColour;

            BodyLibrary = Libraries.FloorItems;

            CurrentLocation = info.Location;
            MapLocation = info.Location;
            GameScene.Scene.MapControl.AddObject(this);
            DrawFrame = info.Image;

            Size = BodyLibrary.GetTrueSize(DrawFrame);
#if PORTABLE
            PrepareFallback(false);
#endif

            DrawY = CurrentLocation.Y;
            
        }
        public void Load(S.ObjectGold info)
        {
            Name = GameLanguage.ClientTextMap.GetLocalization((ClientTextKeys.GoldAmount), info.Gold);


            BodyLibrary = Libraries.FloorItems;

            CurrentLocation = info.Location;
            MapLocation = info.Location;
            GameScene.Scene.MapControl.AddObject(this);

            if (info.Gold < 100)
                DrawFrame = 112;
            else if (info.Gold < 200)
                DrawFrame = 113;
            else if (info.Gold < 500)
                DrawFrame = 114;
            else if (info.Gold < 1000)
                DrawFrame = 115;
            else
                DrawFrame = 116;

            Size = BodyLibrary.GetTrueSize(DrawFrame);
#if PORTABLE
            PrepareFallback(true);
#endif

            DrawY = CurrentLocation.Y;
        }
        public override void Draw()
        {
#if PORTABLE
            if (fallback)
            {
                GroundDropArt.Draw(this, currency, kind);
                return;
            }
#endif
            if (BodyLibrary != null)
                BodyLibrary.Draw(DrawFrame, DrawLocation, DrawColour);
        }

        public override void Process()
        {
            DrawLocation = new Point((CurrentLocation.X - User.Movement.X + MapControl.OffSetX) * MapControl.CellWidth, (CurrentLocation.Y - User.Movement.Y + MapControl.OffSetY) * MapControl.CellHeight);
            DrawLocation.Offset((MapControl.CellWidth - Size.Width) / 2, (MapControl.CellHeight - Size.Height) / 2);
            DrawLocation.Offset(User.OffSetMove);
            DrawLocation.Offset(GlobalDisplayLocationOffset);
            FinalDrawLocation = DrawLocation;

            DisplayRectangle = new Rectangle(DrawLocation, Size);
        }
        public override bool MouseOver(Point p)
        {
            return MapControl.MapLocation == CurrentLocation;
            // return DisplayRectangle.Contains(p);
        }

        public override void DrawName()
        {
#if PORTABLE
            if (fallback)
            {
                DrawCaption(null);
                return;
            }
#endif
            CreateLabel(Color.Transparent, false, true);

            if (NameLabel == null) return;
            NameLabel.Location = new Point(
                DisplayRectangle.X + (DisplayRectangle.Width - NameLabel.Size.Width) / 2,
                DisplayRectangle.Y + (DisplayRectangle.Height - NameLabel.Size.Height) / 2 - 20);
            NameLabel.Draw();
        }

        public override void DrawBehindEffects(bool effectsEnabled)
        {
        }

        public override void DrawEffects(bool effectsEnabled)
        {
            

        }

        public void DrawName(int y)
        {
#if PORTABLE
            if (fallback)
            {
                DrawCaption(y);
                return;
            }
#endif
            CreateLabel(Color.FromArgb(100, 0, 24, 48), true, false);

            NameLabel.Location = new Point(
                DisplayRectangle.X + (DisplayRectangle.Width - NameLabel.Size.Width) / 2,
                DisplayRectangle.Y + y + (DisplayRectangle.Height - NameLabel.Size.Height) / 2 - 20);
            NameLabel.Draw();
        }

        private void CreateLabel(Color backColour, bool border, bool outline)
        {
            NameLabel = GetOrCreateLabel(Name, NameColour, backColour, border, outline);
        }


    }
}
