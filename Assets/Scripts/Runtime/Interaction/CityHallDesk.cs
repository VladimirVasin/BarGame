using UnityEngine;

namespace BarPromenade
{
    internal sealed class CityHallDesk : MonoBehaviour, IInteractable, IDialogueIntroduction
    {
        private CityHallClerk clerk;
        private CityHallWorker worker;
        private Collider pane;
        private Transform key;
        private Light indicator;
        private AudioSource relay;
        private NpcHandPose fingers;
        private CityStreetUtilitySession.Arm right;
        private Vector3 indexPad;
        internal float ContactError { get; private set; }
        private Vector3 keyRest;
        private float clock;
        private bool pressed;
        private int step;
        internal int Id { get; private set; }
        internal DialogueSessionController Session { get; private set; }
        internal bool ButtonDown => pressed && clock < .49f && fingers;
        internal Vector3 Mark { get; private set; }
        public string PromptKey => clerk ? "hall.push" : "hall.ask";
        public Vector3 InteractionPosition => transform.position;

        internal static void Build(Transform parent, int id, Vector3 origin, CityHallWorker employee,
            CityHallClerk reception, Collider glazing)
        {
            var host = CityHallOffices.Child(parent, reception ? (id == -1 ? "Information" : "Collection") :
                CityHallInquiry.Names[id], origin + (reception ? new Vector3(.22f,1.137f,-.355f) : new Vector3(0,.93f,-.34f)));
            var target = host.gameObject.AddComponent<BoxCollider>();
            target.size = new Vector3(.43f,.32f,.195f);
            target.isTrigger = true;
            var desk = host.gameObject.AddComponent<CityHallDesk>();
            desk.Id = id;
            desk.worker = employee;
            desk.pane = glazing;
            desk.clerk = reception;
            desk.Session = host.gameObject.AddComponent<DialogueSessionController>();
            desk.Mark = parent.TransformPoint(origin - Vector3.forward*(reception ? .844f : 1.10f));
            if (!reception) return;
            desk.key = CityHallOffices.Place(host,"OfficeKey",Vector3.zero,out _);
            desk.keyRest = desk.key.position;
            desk.relay = host.gameObject.AddComponent<AudioSource>();
            desk.relay.playOnAwake = false;
            desk.relay.spatialBlend = 1;
            desk.relay.dopplerLevel = 0;
            desk.relay.clip = RecordedFoley.Master("LampClick");
            desk.relay.volume = .32f;
            GameAudioMixer.Route(desk.relay, GameAudioGroup.SfxWorld);
            desk.indicator = CityHallOffices.Child(host,"Transmit",new(.108f,.023f,.012f)).gameObject.AddComponent<Light>();
            desk.indicator.color = new Color(1,.09f,.018f);
            desk.indicator.range = .23f;
            desk.indicator.intensity = .49f;
            desk.indicator.enabled = false;
        }

        public bool CanInteract(PlayerInteractor player)
        {
            if (!player || !isActiveAndEnabled || Session.IsActive || BarMinigameModalLock.IsAnyLocked) return false;
            Vector3 delta = player.transform.position - Mark;
            if (Mathf.Abs(delta.y) > .38f || Mathf.Abs(delta.x) > (clerk ? .76f : .94f) ||
                delta.z > (clerk ? .23f : .54f) || delta.z < -1.09f) return false;
            return !Physics.Linecast(player.transform.position + Vector3.up*1.10f,
                Mark + Vector3.up*1.1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        public void Interact(PlayerInteractor player)
        {
            if (!CanInteract(player)) return;
            var ground = Mark;
            var root = ground + Vector3.up*PlayerFactory.GroundedRootOffset;
            var entry = new PlayerAnimatedInteractionPose(root+PlayerDialogueActions.EntryGroundOffset, Quaternion.identity,
                ground+PlayerDialogueActions.EntryPelvisFromGround);
            var exit = new PlayerAnimatedInteractionPose(root+PlayerDialogueActions.ExitGroundOffset, Quaternion.identity,
                ground+PlayerDialogueActions.ExitPelvisFromGround);
            var staging = new DialogueStagingPlan(entry,ground+PlayerDialogueActions.ActionPelvisFromGround,exit,true,pane);
            step = CityHallInquiry.Step;
            var graph = CityHallInquiry.At(Id,step);
            if (clerk)
            {
                var rig = player.GetComponentInChildren<Player3DAssetRegistry>();
                if (!rig || !rig.TryGetComponent(out fingers)) return;
                right = new CityStreetUtilitySession.Arm(rig,fingers,false);
                indexPad = fingers.ExtendedIndexPad(false);
                clock = 0; pressed = false;
                var mic = new NpcSpeaker(this,transform,DefaultNpcPopulation.HallClerk,
                    NpcEarshotProfile.Conversation,RussianVocalizerGender.Female);
                var person = new DialogueParticipant(mic,clerk.transform,clerk,SpeechFaceProfile.CanneryWoman,clerk.Head);
                Session.BeginGroup(graph,staging,person,default,player,null,null,null,Next,Finish,this);
            }
            else
            {
                bool female = DefaultNpcPopulation.HallWoman(Id);
                var voice = new NpcSpeaker(this,worker.Actor.Head,DefaultNpcPopulation.HallId(Id),
                    NpcEarshotProfile.Conversation,female ? RussianVocalizerGender.Female : RussianVocalizerGender.Male);
                var person = new DialogueParticipant(voice,worker.Root,worker.Face,
                    female ? SpeechFaceProfile.CanneryWoman : SpeechFaceProfile.Foreman);
                if (Session.Begin(graph,staging,person,player,null,Finish,Next)) worker.Talking = true;
            }
        }

        private void Next(DialogueNode node)
        {
            if (node.Kind == DialogueNodeKind.End) CityHallInquiry.Heard(Id, step);
        }

        // Shared positioned Listen pose supplies the neutral endpoints and holds the
        // feet. A spring button is momentary; the relay stays latched until hangup.
        bool IDialogueIntroduction.Present(float seconds, out bool failed)
        {
            failed = !fingers || !key || !clerk ||
                (clock == 0 && !fingers.TryCaptureGrip(this,false,NpcHandGripKind.Pointing,exclusive:true));
            if (failed) return false;
            clock += seconds;
            float extension = Mathf.SmoothStep(0,1,clock/.31f)*(1-Mathf.SmoothStep(0,1,(clock-.49f)/.34f));
            float depression = Mathf.SmoothStep(0,1,(clock-.31f)/.08f)*(1-Mathf.SmoothStep(0,1,(clock-.49f)/.065f));
            key.position = keyRest + Vector3.forward * (.021f*depression);
            fingers.SetOwnedGrip(this,false,extension);
            Vector3 target = key.position - Vector3.forward*.004f;
            right.Point(target,indexPad,transform,extension);
            ContactError = Vector3.Distance(target,right.Tip(indexPad));
            if (!pressed && clock >= .36f)
            {
                pressed = true;
                indicator.enabled = true;
                if (relay.clip) relay.Play();
                clerk.Serve(Mark.x);
            }
            return clock >= .855f && clerk.AtWindow;
        }

        void IDialogueIntroduction.Release()
        {
            if (key) key.position = keyRest;
            if (fingers) fingers.ReleaseGrip(this,false);
            fingers = null;
            right = default;
        }

        private void Finish()
        {
            if (worker != null) worker.Talking = false;
            if (indicator) indicator.enabled = false;
            if (clerk) clerk.HangUp();
            if (pressed && relay && relay.isActiveAndEnabled && relay.clip) relay.Play();
            pressed = false;
        }
    }
}
