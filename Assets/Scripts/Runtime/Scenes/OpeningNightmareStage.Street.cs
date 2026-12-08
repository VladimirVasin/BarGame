using UnityEngine;

namespace BarPromenade
{
    internal sealed partial class OpeningNightmareStage
    {
        private CharacterController walker;
        private Transform printTemplate;
        private readonly Transform[] prints = new Transform[96];
        private int nextPrint;
        private readonly Vector4[] skyTracks = new Vector4[8];
        internal static Vector4[] SkyTracks => active.skyTracks;
        private Vector3 lastStep;
        private const float WalkSpeed = 2.35f, StepLength = .79f;
        private Vector3 walkVelocity;
        private SecondOrderFilter trailingX = new(7f,1f), trailingZ = new(7f,1f);
        // In village axes so turning the camera cannot rotate carried momentum.
        internal Vector3 UpperBodyLag { get; private set; }
        private float verticalSpeed, bodyYaw, gaitWeight;
        internal Vector3 StreetPosition => walker.transform.localPosition;
        private bool OnTimberDeck => StreetPosition.z < -85.75f && Mathf.Abs(StreetPosition.x)<1.83f;
        internal int TrackCount { get; private set; }

        private void BuildStreet()
        {
            Transform feet = Pivot(set,"Dream walker",new Vector3(0,.075f,StreetStart));
            feet.gameObject.layer = DreamLayer;
            walker = feet.gameObject.AddComponent<CharacterController>();
            walker.height = 1.70f;
            walker.center = Vector3.up*.85f;
            walker.radius = .26f;
            walker.stepOffset = .27f;
            walker.slopeLimit = 48;
            walker.skinWidth = .025f;
            walker.minMoveDistance = 0;
            walker.enabled = false;
            for (int i=0;i<prints.Length;i++)
            {
                var stamp = Object.Instantiate(printTemplate,set,false);
                prints[i] = stamp;
                stamp.gameObject.SetActive(false);
            }
            printTemplate.gameObject.SetActive(false);
            // Closed doors guard the well while the player can circle the house.
            var seal = Pivot(leaf,"Door collision",new Vector3(.55f,1.1f,0));
            seal.gameObject.layer = DreamLayer;
            seal.gameObject.AddComponent<BoxCollider>().size = new Vector3(1.10f,2.20f,.10f);
        }

        private Pose WalkStreet(float dt)
        {
            if (!walker.enabled) walker.enabled = true;
            Vector2 input = GameCursor.ApplicationFocused ? Vector2.ClampMagnitude(GameInput.ReadModalMovement(),1) : Vector2.zero;
            Quaternion heading = set.rotation*Quaternion.Euler(0,yaw,0);
            Vector3 before = walker.transform.position;
            Vector3 target = heading*new Vector3(input.x,0,input.y)*WalkSpeed;
            if (!GameCursor.ApplicationFocused) walkVelocity = Vector3.zero;
            // Integrate drag in world space so turning does not rotate existing momentum.
            float response = input == Vector2.zero ? .32f : .54f;
            float follow = 1-Mathf.Exp(-dt/response);
            Vector3 travel = target*dt + (walkVelocity-target)*(response*follow);
            walkVelocity = Vector3.Lerp(walkVelocity,target,follow);
            if (walker.isGrounded && verticalSpeed < 0) verticalSpeed = -1.2f;
            verticalSpeed = Mathf.Max(-12,verticalSpeed-19*dt);
            var contact = walker.Move(travel + Vector3.up*(verticalSpeed*dt));
            lastStep = Vector3.ProjectOnPlane(walker.transform.position-before,Vector3.up);
            if ((contact & CollisionFlags.Sides) != 0 && dt > 0)
                walkVelocity = Vector3.ClampMagnitude(lastStep/dt,walkVelocity.magnitude);
            bodyYaw = Mathf.LerpAngle(bodyYaw,yaw,1-Mathf.Exp(-dt/.17f));
            Vector3 motion = dt > 0 ? Vector3.ClampMagnitude(lastStep/dt,WalkSpeed) : Vector3.zero;
            Vector3 pace = set.InverseTransformDirection(motion)/WalkSpeed;
            UpperBodyLag = new Vector3(trailingX.Advance(pace.x,dt)-pace.x,0,trailingZ.Advance(pace.z,dt)-pace.z);
            float speed = motion.magnitude;
            gaitWeight = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,WalkSpeed*.88f,speed));
            Vector3 local = StreetPosition;
            streetZ = local.z;
            float previous = stride;
            stride += lastStep.magnitude;
            if (Mathf.FloorToInt(stride/StepLength) > Mathf.FloorToInt(previous/StepLength))
            {
                bool deck = OnTimberDeck;
                home.Audio.TryPlay(deck ? RetroSfxId.FootstepWood : RetroSfxId.FootstepSnow,walker.transform.position,.58f);
                if (!deck) StampFoot(heading);
            }
            // The eye stays inside the collision capsule, clear of the moving collar.
            Vector3 eye = walker.transform.position+Vector3.up*1.65f+heading*Vector3.forward*.20f;
            return new Pose(eye,heading*Quaternion.Euler(pitch,0,0));
        }

        private void StampFoot(Quaternion heading)
        {
            Vector3 point = walker.transform.position + heading*Vector3.right*((nextPrint&1)==0 ? -.105f : .105f);
            // The hit can be the sloping face of a drift. Probe from below the capsule's waist.
            if (!Physics.Raycast(point+Vector3.up*.36f,Vector3.down,out var hit,.65f,DreamMask,QueryTriggerInteraction.Ignore)) return;
            Transform print = prints[nextPrint];
            nextPrint = (nextPrint+1)%prints.Length;
            TrackCount++;
            print.SetPositionAndRotation(hit.point+hit.normal*.009f,
                Quaternion.LookRotation(Vector3.ProjectOnPlane(heading*Vector3.forward,hit.normal),hit.normal));
            print.gameObject.SetActive(true);
            Vector3 local = set.InverseTransformPoint(hit.point);
            Vector3 direction = set.InverseTransformDirection(heading*Vector3.forward);
            int slot = (nextPrint+skyTracks.Length-1)%skyTracks.Length;
            skyTracks[slot] = new Vector4(local.x,local.z,direction.x,direction.z);
        }

        private float DoorDistance(Pose eye, out bool clear)
        {
            Vector3 toHandle = DoorHandle-eye.position;
            float distance = toHandle.magnitude;
            clear = !Physics.Raycast(eye.position,toHandle.normalized,out var hit,
                Mathf.Max(0,distance-.19f),DreamMask,QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(leaf);
            return distance;
        }
    }
}
