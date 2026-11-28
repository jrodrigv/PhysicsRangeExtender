using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PhysicsRangeExtender
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TerrainExtender : MonoBehaviour
    {
        public enum LandedVesselsStates
        {
            NotFocused,
            Focusing,
            Focused,
            Lifted,
            Landed
        }

        private static readonly object _publicProtectionOwner = new object();
        private static readonly HashSet<object> _protectionOwners = new HashSet<object>();
        private const float TerrainLoadingCrashTolerance = 1000f;
        private readonly Dictionary<Part, float> _originalCrashTolerances = new Dictionary<Part, float>();
        private static bool _previousCrashDamage;
        private static bool _previousUnbreakableJoints;
        private bool _flightReady;
        private bool _initialLoading = true;
        private bool _loading;
        private Vessel _tvel;
        private Vessel _focusedVessel;

        internal static TerrainExtender Instance { get; private set; }
        public static List<VesselLandedState> VesselsLandedToLoad { get; set; } = new List<VesselLandedState>();

        private void Awake()
        {
            Instance = this;
            GameEvents.onFlightReady.Add(OnFlightReady);
        }

        private void OnFlightReady()
        {
            _flightReady = true;
        }

        internal static void QueueLandedVessel(Vessel vessel)
        {
            if (VesselsLandedToLoad.Any(x => x.Vessel == vessel)) return;

            VesselsLandedToLoad.Add(new VesselLandedState
            {
                Vessel = vessel,
                InitialAltitude = vessel.altitude,
                InitialPosition = vessel.vesselTransform.position,
                LandedState = LandedVesselsStates.NotFocused
            });
        }

        internal static void SuspendLandedVesselLoading()
        {
            foreach (var state in VesselsLandedToLoad)
            {
                if (state.LandedState == LandedVesselsStates.Focusing ||
                    state.LandedState == LandedVesselsStates.Focused ||
                    state.LandedState == LandedVesselsStates.Lifted)
                    state.RestoreLandedPosition();
            }

            VesselsLandedToLoad.Clear();
        }

        public static void UpdateSphere()
        {
            var body = FlightGlobals.currentMainBody;
            var pqs = body == null ? null : body.pqsController;
            if (pqs == null) return;

            pqs.detailAltitudeMax = Mathf.Max(PreSettings.GlobalRange * 1000f, 100000);
            pqs.visRadAltitudeMax = Mathf.Max(PreSettings.GlobalRange * 1000f, 100000);
            pqs.collapseAltitudeMax = Mathf.Max(PreSettings.GlobalRange * 1000f, 100000) * 10;
            pqs.detailSeaLevelQuads = 0;
            pqs.detailAltitudeQuads = 0;
            pqs.maxQuadLenghtsPerFrame = 0.03f;
            pqs.visRadSeaLevelValue = 200;
            pqs.collapseSeaLevelValue = 200;
            pqs.StartUpSphere();
        }

        private void FixedUpdate()
        {
            if (!PreSettings.ConfigLoaded || !PreSettings.ModEnabled || !PreSettings.TerrainExtenderEnabled)
            {
                CancelTerrainLoading();
                return;
            }
            // The launch backup must capture the player's vessel before terrain processing changes focus.
            if (!_flightReady || !FlightGlobals.ready) return;
            if (!PhysicsRangeExtender.ShouldLandedVesselsBeLoaded())
            {
                CancelTerrainLoading();
                return;
            }
            if (FlightGlobals.currentMainBody == null) return;
            if (FlightGlobals.currentMainBody.pqsController == null) return;
            if (FlightGlobals.currentMainBody.pqsController.isBuildingMaps) return;

            ExtendTerrainForLandedVessels();
        }

        internal void CancelTerrainLoading()
        {
            SuspendLandedVesselLoading();
            FinishTerrainLoading();
        }

        private void ExtendTerrainForLandedVessels()
        {
            InitialFetch();

            VesselsLandedToLoad.RemoveAll(x => x.Vessel == null || !x.Vessel.loaded ||
                x.Vessel.mainBody != FlightGlobals.currentMainBody ||
                (x.LandedState == LandedVesselsStates.NotFocused &&
                    (x.Vessel.isActiveVessel || !SortaLanded(x.Vessel))));

            if (VesselsLandedToLoad.Count == 0)
            {
                FinishTerrainLoading();
                return;
            }

            if (!_loading)
            {
                _loading = true;
                SetNoCrashDamage(this, true);

                _tvel = FlightGlobals.ActiveVessel;
            }

            foreach (var currentVesselData in VesselsLandedToLoad)
            {
                var currentVessel = currentVesselData.Vessel;

                if (currentVessel == null) continue;

                switch (currentVesselData.LandedState)
                {
                    case LandedVesselsStates.NotFocused:

                       
                        if (currentVesselData.Vessel != _tvel)
                        {
                            if (VesselsLandedToLoad.Any(x =>
                                x.Vessel != currentVessel && x.LandedState == LandedVesselsStates.Focusing)) return;

                            if (InternalCamera.Instance.isActiveAndEnabled)
                            {
                                InternalCamera.Instance.DisableCamera();
                                CameraManager.Instance.SetCameraFlight();
                            }

                            ProtectVesselParts(currentVessel);

                            PrepareLandedOrbitForFocus(currentVessel);
                            _focusedVessel = currentVessel;
                            FlightGlobals.ForceSetActiveVessel(currentVessel);
                            CameraManager.Instance.SetCameraFlight();

                            //UpdateSphere();
                            currentVesselData.LandedState = LandedVesselsStates.Focusing;
                            currentVesselData.TimeOfState = Time.time;
                        }
                        else
                        {
                            currentVesselData.LandedState = LandedVesselsStates.Focused;
                        }

                        currentVessel.SetPosition(currentVesselData.GetLiftPosition());
                        currentVessel.SetWorldVelocity(Vector3.zero);
                        break;
                    case LandedVesselsStates.Focusing:

                        if (Time.time - currentVesselData.TimeOfState > 2)
                        {
                            currentVesselData.LandedState = LandedVesselsStates.Focused;

                            foreach (var vesselLandedState in VesselsLandedToLoad.Where(x =>x.LandedState == LandedVesselsStates.NotFocused && Vector3.Distance(currentVessel.CoM, x.Vessel.CoM) < 2500))
                            {
                                vesselLandedState.LandedState = LandedVesselsStates.Focused;
                            }
                        }
                        currentVessel.SetPosition(currentVesselData.GetLiftPosition());
                        currentVessel.SetWorldVelocity(Vector3.zero);
                        break;
                    case LandedVesselsStates.Focused:

                        currentVessel.SetPosition(currentVesselData.GetLiftPosition());
                        currentVessel.SetWorldVelocity(Vector3.zero);
                        currentVessel.UpdateLandedSplashed();
                            currentVesselData.LandedState = LandedVesselsStates.Lifted;
                        
                        break;
                    case LandedVesselsStates.Lifted:

                        if (!currentVessel.Landed)
                        {
                            currentVessel.SetWorldVelocity(currentVessel.gravityForPos.normalized * 20.0f * Time.fixedDeltaTime);

                            currentVessel.UpdateLandedSplashed();
                        }
                        else
                        {
                            // Packing and ease-in can preserve the landed flag while the craft is still lifted.
                            if (currentVessel.packed || currentVesselData.IsStillLifted())
                                currentVesselData.RestoreLandedPosition();
                            else currentVessel.SetWorldVelocity(Vector3.zero);
                            currentVesselData.LandedState = LandedVesselsStates.Landed;
                        }

                        break;
                    case LandedVesselsStates.Landed:
                        currentVessel.SetWorldVelocity(Vector3.zero);
                        break;
                  
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }

            VesselsLandedToLoad.RemoveAll(x => x.LandedState == LandedVesselsStates.Landed);

            if (VesselsLandedToLoad.Count == 0)
            {
                FinishTerrainLoading();
            }
            else if (VesselsLandedToLoad.All(x => x.LandedState != LandedVesselsStates.NotFocused && x.LandedState != LandedVesselsStates.Focusing))
            {
                ReturnToPreviousVessel();
            }
        }

        private void ReturnToPreviousVessel()
        {
            if (_focusedVessel != null && FlightGlobals.ActiveVessel == _focusedVessel &&
                _tvel != null && _tvel.loaded && _tvel.mainBody == FlightGlobals.currentMainBody)
            {
                FlightGlobals.ForceSetActiveVessel(_tvel);
                CameraManager.Instance.SetCameraFlight();
            }

            _focusedVessel = null;
        }

        private void FinishTerrainLoading()
        {
            if (!_loading) return;
            try
            {
                ReturnToPreviousVessel();
            }
            finally
            {
                RestoreCrashTolerances();
                SetNoCrashDamage(this, false);
                _loading = false;
                _tvel = null;
                _focusedVessel = null;
            }
        }

        private void OnDestroy()
        {
            GameEvents.onFlightReady.Remove(OnFlightReady);
            if (Instance == this) Instance = null;
            VesselsLandedToLoad.Clear();
            RestoreCrashTolerances();
            SetNoCrashDamage(this, false);
        }

        private void ProtectVesselParts(Vessel vessel)
        {
            foreach (var part in vessel.parts)
            {
                if (part.crashTolerance >= TerrainLoadingCrashTolerance || _originalCrashTolerances.ContainsKey(part))
                    continue;

                _originalCrashTolerances.Add(part, part.crashTolerance);
                part.crashTolerance = TerrainLoadingCrashTolerance;
            }
        }

        private void RestoreCrashTolerances()
        {
            foreach (var entry in _originalCrashTolerances)
            {
                if (entry.Key != null && entry.Key.crashTolerance == TerrainLoadingCrashTolerance)
                    entry.Key.crashTolerance = entry.Value;
            }

            _originalCrashTolerances.Clear();
        }

        private static void PrepareLandedOrbitForFocus(Vessel vessel)
        {
            var orbit = vessel.orbit;
            if (!vessel.Landed || vessel.Splashed || HasUsableConic(orbit)) return;

            // A just-loaded landed vessel can still have its on-rails placeholder
            // orbit. MakeActive attaches the solver before physics can refresh it.
            var body = vessel.mainBody;
            var worldPosition = vessel.GetWorldPos3D();
            var position = (worldPosition - body.position).xzy;
            var velocity = body.getRFrmVel(worldPosition).xzy;
            var rigidbody = vessel.rootPart == null ? null : vessel.rootPart.rb;
            if (!vessel.packed && rigidbody != null && !rigidbody.isKinematic)
            {
                velocity = ((Vector3d)rigidbody.GetPointVelocity(worldPosition) + Krakensbane.GetFrameVelocity()).xzy +
                           orbit.GetRotFrameVelAtPos(body, position);
            }

            var angularMomentumSqr = Vector3d.Cross(position, velocity).sqrMagnitude;
            var ut = Planetarium.GetUniversalTime();
            if (angularMomentumSqr <= 0 || !IsFinite(angularMomentumSqr) ||
                body.gravParameter <= 0 || !IsFinite(body.gravParameter) || !IsFinite(ut)) return;

            // Some surface positions cannot yield a usable conic, for example
            // the stationary pole of a body. Keep the terrain focus path open.
            var prediction = new Orbit();
            prediction.UpdateFromStateVectors(position, velocity, body, ut);
            if (HasUsableConic(prediction))
            {
                orbit.UpdateFromStateVectors(position, velocity, body, ut);
            }
        }

        private static bool HasUsableConic(Orbit orbit)
        {
            return orbit.semiMajorAxis != 0 && IsFinite(orbit.semiMajorAxis) &&
                   orbit.eccentricity != 1 && IsFinite(orbit.eccentricity) &&
                   IsFinite(orbit.meanAnomalyAtEpoch) && IsFinite(orbit.ObT);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private void InitialFetch()
        {
            if (_initialLoading && FlightGlobals.VesselsLoaded.Count >= 1)
            {
                foreach (var vessel in FlightGlobals.VesselsLoaded)
                {
                    if (vessel.isActiveVessel) continue;

                    if ((vessel.Landed || SortaLanded(vessel)) &&
                        vessel.vesselType != VesselType.Debris)
                        QueueLandedVessel(vessel);
                }

                _initialLoading = false;
            }
        }

        private void Update()
        {
            if (!PreSettings.ConfigLoaded) return;
            if (!PreSettings.ModEnabled) return;
            if (!PreSettings.TerrainExtenderEnabled) return;

            ShowMessageTerrainStatus();
        }

        private void ShowMessageTerrainStatus()
        {
            if (VesselsLandedToLoad.Count == 0) return;

            var overallStatus = LandedVesselsStates.NotFocused;

            if (VesselsLandedToLoad.Any(x => x.LandedState == LandedVesselsStates.NotFocused))
                overallStatus = LandedVesselsStates.NotFocused;
            else if (VesselsLandedToLoad.Any(x => x.LandedState == LandedVesselsStates.Focusing))
                overallStatus = LandedVesselsStates.Focusing;
            else if (VesselsLandedToLoad.Any(x => x.LandedState == LandedVesselsStates.Focused))
                overallStatus = LandedVesselsStates.Focused;
            else if (VesselsLandedToLoad.Any(x => x.LandedState == LandedVesselsStates.Lifted))
                overallStatus = LandedVesselsStates.Lifted;
            else if (VesselsLandedToLoad.Any(x => x.LandedState == LandedVesselsStates.Landed))
                overallStatus = LandedVesselsStates.Landed;

            switch (overallStatus)
            {
                case LandedVesselsStates.NotFocused:
                    ScreenMessages.PostScreenMessage(
                        "[PhysicsRangeExtender]Extending terrain: focusing landed vessels.", 3f,
                        ScreenMessageStyle.UPPER_CENTER);
                    break;
                case LandedVesselsStates.Focusing:
                    ScreenMessages.PostScreenMessage(
                        "[PhysicsRangeExtender]Extending terrain: focusing landed vessels.", 3f,
                        ScreenMessageStyle.UPPER_CENTER);
                    break;
                case LandedVesselsStates.Focused:
                    ScreenMessages.PostScreenMessage(
                        "[PhysicsRangeExtender]Extending terrain: lifting vessels.", 3f,
                        ScreenMessageStyle.UPPER_CENTER);
                    break;
                case LandedVesselsStates.Lifted:
                    ScreenMessages.PostScreenMessage(
                        "[PhysicsRangeExtender]Extending terrain: landing vessels.", 3f,
                        ScreenMessageStyle.UPPER_CENTER);
                    break;
                case LandedVesselsStates.Landed:
                    ScreenMessages.PostScreenMessage(
                        "[PhysicsRangeExtender]Extending terrain: switching to previous vessel.", 3f,
                        ScreenMessageStyle.UPPER_CENTER);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        public static void DeactivateNoCrashDamage()
        {
            SetNoCrashDamage(_publicProtectionOwner, false);
        }

        public static void ActivateNoCrashDamage()
        {
            SetNoCrashDamage(_publicProtectionOwner, true);
        }

        internal static void SetNoCrashDamage(object owner, bool active)
        {
            if (active)
            {
                if (!_protectionOwners.Add(owner) || _protectionOwners.Count != 1) return;
                _previousCrashDamage = CheatOptions.NoCrashDamage;
                _previousUnbreakableJoints = CheatOptions.UnbreakableJoints;
                CheatOptions.NoCrashDamage = true;
                CheatOptions.UnbreakableJoints = true;
            }
            else if (_protectionOwners.Remove(owner) && _protectionOwners.Count == 0)
            {
                if (CheatOptions.NoCrashDamage) CheatOptions.NoCrashDamage = _previousCrashDamage;
                if (CheatOptions.UnbreakableJoints) CheatOptions.UnbreakableJoints = _previousUnbreakableJoints;
            }
        }

        public static bool SortaLanded(Vessel v)
        {
            if (v.Splashed) return false;

            return v.mainBody.GetAltitude(v.CoM) - Math.Max(v.terrainAltitude, 0) < 100;
        }

        public class VesselLandedState
        {
            private Vector3d _initialPosition;
            private CelestialBody _anchorBody;
            private double _latitude;
            private double _longitude;
            private double _altitude;
            private bool _wasLanded;
            private Vessel.Situations _initialSituation;

            public Vessel Vessel { get; set; }
            public LandedVesselsStates LandedState { get; set; }
            public double InitialAltitude { get; set; }

            public double TimeOfState { get; set; }

            public Vector3d InitialPosition
            {
                get { return _initialPosition; }
                set
                {
                    _initialPosition = value;
                    CaptureSurfaceAnchor();
                    _wasLanded = Vessel != null && Vessel.Landed;
                    if (_wasLanded) _initialSituation = Vessel.situation;
                }
            }

            private void CaptureSurfaceAnchor()
            {
                _anchorBody = Vessel == null ? null : Vessel.mainBody;
                if (_anchorBody != null)
                {
                    _anchorBody.GetLatLonAlt(_initialPosition, out _latitude, out _longitude, out _altitude);
                }
            }

            internal Vector3d GetLiftPosition()
            {
                // Resolve the same surface point after the world origin or rotating frame moves.
                if (_anchorBody == null) CaptureSurfaceAnchor();
                var position = _anchorBody.GetWorldSurfacePosition(_latitude, _longitude, _altitude);
                return position + (position - _anchorBody.position).normalized * Vessel.vesselSize.magnitude;
            }

            internal bool IsStillLifted()
            {
                return _wasLanded && Vessel.altitude - _altitude > Math.Max(0.1, Vessel.vesselSize.magnitude * 0.5);
            }

            internal void RestoreLandedPosition()
            {
                if (!_wasLanded || Vessel == null || !Vessel.loaded || _anchorBody == null ||
                    Vessel.mainBody != _anchorBody) return;

                // Restore the surface state when the temporary lift cannot be lowered by physics.
                Vessel.SetWorldVelocity(Vector3d.zero);
                Vessel.Landed = true;
                Vessel.situation = _initialSituation;
                Vessel.GoOnRails();
                Vessel.SetPosition(_anchorBody.GetWorldSurfacePosition(_latitude, _longitude, _altitude));
                Vessel.latitude = _latitude;
                Vessel.longitude = _longitude;
                Vessel.altitude = _altitude;
                Vessel.orbitDriver.SetOrbitMode(OrbitDriver.UpdateMode.IDLE);
            }
        }
    }
}
