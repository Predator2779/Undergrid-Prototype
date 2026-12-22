using System;
using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        [SerializeField, Tooltip("Фоновый спрайт из сцены")] private SpriteRenderer _starTile;
        [SerializeField, Tooltip("Шейдер бесшовного звёздного поля")] private Shader _skyShader;
        [SerializeField, Tooltip("Фоновая музыка рейса")] private AudioClip _ambient;
        private RunMenu _runMenu;
        private AudioSource _music;
        private ParallaxSky _sky;
        private bool _running;
        private bool _emergencyUsed;
        private bool _emergencyPulse;
        private float _nextSimulation;
        private bool _climbing;
        private float _ladderHeight;

        private System.Collections.IEnumerator Start()
        {
            RunArchive.ConsumeLaunch(out var saved);
            if (saved != null)
            {
                RestoreRun(saved);
                _field.RequireSurface(_savedSupport);
                _field.RequireSurface(_savedTow);
                _field.PumpRegions();
                while (_field.WaitingForSurface)
                {
                    yield return null;
                    _field.PumpRegions();
                }
                RestoreContacts(saved);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.ExpeditionStart.Auto();
#endif
            PrepareCampaign();
            _field.SetSimulationOrigin(Pilot.position, _ship.position);
            _camera.transform.position = new Vector3(Pilot.position.x, Pilot.position.y, -10);
            _cameraAngle = Pilot.rotation;
            _camera.transform.rotation = Quaternion.Euler(0, 0, _cameraAngle);
            _camera.orthographicSize = _zoom;
            _running = true;
            _runMenu.MarkRunning();
            if (saved == null) SaveRun();
        }

        private void OnApplicationQuit()
        {
            if (_running) SaveRun();
        }

        private RunArchive.PendingSave _recoverySave;

        private bool SaveRun() => SaveSnapshot(false);

        private void AdvanceRecoverySave(bool finish)
        {
            if (_recoverySave == null || !_recoverySave.Advance(finish)) return;
            if (!_recoverySave.Succeeded) Notify("Сохранение недоступно");
            _recoverySave = null;
        }

        private bool SaveSnapshot(bool incremental)
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Save);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.Save.Auto();
#endif
            if (!_running) return false;
            // Более новый снимок заменяет незавершённый до повторного использования PackedGeology.
            _recoverySave?.Dispose();
            _recoverySave = null;
            var stacks = new List<RunArchive.Stack>();
            foreach (Sortie.Place place in Enum.GetValues(typeof(Sortie.Place)))
            foreach (var stack in Cargo.Items(place))
                stacks.Add(new RunArchive.Stack
                {
                    id = stack.Key.Id, name = stack.Key.Name, value = stack.Key.Value,
                    count = stack.Value, place = (int)place
                });
            Rigidbody2D support = _parking.IsParked ? _parking.Support : null;
            int asteroid = support && support.TryGetComponent(out Asteroid rock) ? _field.IndexOf(rock) : -1;
            var bodies = _field.CaptureBodies();
            var snapshot = new RunArchive.SnapshotHeader
            {
                options = RunArchive.Options ?? RunArchive.WorldOptions.Defaults(),
                exploredTiles = _field.CaptureRegions(), regionProgress = _field.CaptureRegionProgress(),
                deferredLandmarks = _field.CaptureLandmarks(), deposits = _field.CaptureDeposits(),
                drops = _effects.CaptureDrops(), stacks = stacks,
                credits = Cargo.Credits, charge = Cargo.Charge, oxygen = _oxygen, fuel = Fuel,
                warehouseCapacity = Cargo.WarehouseSize, upgrades = Contract.GearMask, gearLevels = Contract.CaptureLevels(),
                acceptedJobs = _acceptedJobs, trackedJobs = _trackedJobs,
                campaignChapter = (int)_campaign.Current, receiverReady = ReceiverOnline,
                campaignSurveyed = _campaign.Surveyed, carryingSource = _campaign.CarryingSource,
                journal = _journal, mined = _mined, sold = Cargo.UnitsSold, recovered = _recovered,
                crystalsSold = Cargo.CrystalUnitsSold, surveyedCrystalloid = _surveyedCrystalloid,
                reinforced = Contract.Reinforced, completed = Contract.Completed, emergencyUsed = _emergencyUsed,
                docked = _parking.AtStation, support = asteroid, tow = _field.IndexOf(Tow),
                towAnchor = _cable.Anchor, towLength = _cable.Length,
                hasStationPose = true, stationPosition = _port.Support.position, stationVelocity = _port.Support.linearVelocity,
                hull = Hull,
                mode = IsPiloting ? 0 : InsideCarrier ? 1 : InsideStation ? 3 : _climbing ? 4 : 2,
                deckPosition = _climbing ? _ladderHeight : InsideStation ? _port.DeckX : _cabin.DeckPosition,
                stationInteriorHeight = _port.InteriorLadderHeight,
                shipPosition = _ship.position, shipAngle = _ship.rotation, shipVelocity = _ship.linearVelocity,
                shipFlip = _shipSprite.flipX, minerPosition = _miner.position, minerAngle = _miner.rotation,
                minerVelocity = _miner.linearVelocity
            };

            var save = new RunArchive.PendingSave(snapshot, bodies);
            if (incremental)
            {
                _recoverySave = save;
                return true;
            }
            save.Advance(true);
            return save.Succeeded;
        }

        private Asteroid _savedSupport, _savedTow;

        private void RestoreRun(RunArchive.Snapshot saved)
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Restore);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.Restore.Auto();
#endif
            _field.RestoreRegions(saved.exploredTiles);
            _field.RestoreRegionProgress(saved.regionProgress);
            _field.RestoreLandmarks(saved.deferredLandmarks);
            _field.RestoreDeposits(saved.deposits);
            (_savedSupport, _savedTow) = _field.RestoreBodies(saved.bodies, saved.version, saved.support, saved.tow);
            int warehouse = saved.version < 7 ? Mathf.Max(0, saved.warehouseCapacity - 80) + Sortie.ExpeditionWarehouse : saved.warehouseCapacity;
            Contract.Restore(saved.reinforced, saved.completed, saved.upgrades, saved.gearLevels);
            int chapter = saved.version < 9 && saved.completed ? (int)SectorSilence.Chapter.Radar : saved.campaignChapter;
            _campaign.Restore(chapter, saved.receiverReady, saved.campaignSurveyed, saved.carryingSource);
            Cargo = new Sortie(_packSize + Contract.Level(RecoveryContract.Gear.Pack),
                _holdSize + 5 * Contract.Level(RecoveryContract.Gear.Hold), Mathf.Max(1, warehouse));
            _acceptedJobs = saved.acceptedJobs;
            _trackedJobs = saved.trackedJobs;
            _journal = saved.journal;
            _mined = saved.mined;
            _recovered = saved.recovered;
            _surveyedCrystalloid = saved.surveyedCrystalloid;
            Cargo.RestoreState(saved.credits, saved.charge, saved.mode is 0 or 1, saved.sold, saved.crystalsSold);
            foreach (RunArchive.Stack stack in saved.stacks)
                Cargo.RestoreStack((Sortie.Place)stack.place, new CargoKind(stack.id, stack.name, stack.value), stack.count);
            _emergencyUsed = saved.emergencyUsed;
            Fuel = saved.fuel;
            Hull = saved.version >= 7 ? Mathf.Clamp(saved.hull, 0, 100) : 100;
            _shipLost = Hull <= 0;
            if (saved.hasStationPose)
            {
                _port.Support.position = saved.stationPosition;
                _port.Support.transform.position = saved.stationPosition;
                _port.Support.linearVelocity = saved.stationVelocity;
            }
            _oxygen = saved.oxygen;
            _shipSprite.flipX = saved.shipFlip;
            _parking.Lift(false);
            _ship.transform.SetPositionAndRotation(saved.shipPosition, Quaternion.Euler(0, 0, saved.shipAngle));
            _ship.position = saved.shipPosition;
            _ship.rotation = saved.shipAngle;
            _ship.linearVelocity = saved.shipVelocity;
            _field.SetSimulationOrigin(saved.mode is 2 or 4 ? saved.minerPosition : saved.shipPosition, saved.shipPosition);
        }

        private void RestoreContacts(RunArchive.Snapshot saved)
        {
            Asteroid support = _savedSupport;
            if (saved.docked || support)
                _parking.RestoreParked(saved.docked ? _port.Support : support.Body, saved.shipPosition, saved.shipAngle);
            Asteroid load = _savedTow;
            _savedSupport = _savedTow = null;
            if (load) _cable.Attach(load, saved.towAnchor, saved.towLength);
            if (saved.mode == 1)
            {
                _cabin.RestoreDeck(saved.deckPosition);
                SetViewZoom(_cabinZoom);
            }
            else if (saved.mode == 3) EnterStation(saved.deckPosition, saved.stationInteriorHeight);
            else if (saved.mode == 4) EnterLadder(saved.deckPosition);
            else if (saved.mode == 2)
            {
                _miner.gameObject.SetActive(true);
                _miner.simulated = true;
                PlaceMiner(saved.minerPosition, saved.minerAngle);
                _miner.linearVelocity = saved.minerVelocity;
                SetViewZoom(_minerDefaultZoom);
            }
            if (saved.drops != null)
                foreach (RunArchive.Drop drop in saved.drops)
                    _effects.RestoreDrop(drop);
            Physics2D.SyncTransforms();
        }

        private void EnterStation(float? savedDeck = null, float savedHeight = 0)
        {
            _port.Enter(savedDeck, savedHeight);
            _miner.gameObject.SetActive(true);
            _miner.simulated = false;
            _motor.Reset();
            Cargo.Recharge();
            _oxygen = 100;
            _emergencyUsed = false;
            SetViewZoom(3.35f);
            PlaceMiner(_port.DeckPosition, 0);
            CancelDig();
            ResetIntent();
            _aimCell = null;
            HoverLabel = null;
        }

        private void ExitStation()
        {
            _port.Exit();
            PlaceMiner(_port.Entrance, 0);
            _miner.simulated = true;
            _miner.linearVelocity = _port.Support.GetPointVelocity(_port.Entrance);
            _motor.Reset();
            Physics2D.SyncTransforms();
            SetViewZoom(_minerDefaultZoom);
            ResetIntent();
        }

        private void EnterLadder(float height)
        {
            _climbing = true;
            _ladderHeight = Mathf.Clamp(height, 0, StationPort.AntennaHeight);
            _miner.gameObject.SetActive(true);
            _miner.simulated = false;
            _motor.Reset();
            _oxygen = 100;
            _aimCell = null;
            HoverLabel = null;
            CancelDig();
            ResetIntent();
            PlaceMiner(_port.LadderPosition(_ladderHeight), 0);
        }

        private void Climb(float input, float seconds)
        {
            _ladderHeight = Mathf.Clamp(_ladderHeight + input * (seconds * 2.45f), 0, StationPort.AntennaHeight);
            PlaceMiner(_port.LadderPosition(_ladderHeight), 0);
        }

        private void LeaveLadder()
        {
            _climbing = false;
            bool onDeck = _ladderHeight < 0.27f;
            _miner.simulated = true;
            PlaceMiner(_port.LadderPosition(onDeck ? 0 : _ladderHeight) + Vector2.right * 0.42f, 0);
            _motor.Reset();
            _miner.linearVelocity = onDeck ? Vector2.zero : Vector2.right * 0.65f;
            if (onDeck)
            {
                Physics2D.SyncTransforms();
                _motor.Move(Vector2.zero, true, false, 0, _minerSpeed, _surfaceTolerance);
            }
            ResetIntent();
        }

        private void PlaceMiner(Vector2 point, float angle)
        {
            _miner.transform.SetPositionAndRotation(point, Quaternion.Euler(0, 0, angle));
            _miner.position = point;
            _miner.rotation = angle;
        }

        private void Die()
        {
            foreach (var stack in Cargo.SpillPack())
                _effects.Drop(FlightEffects.CargoTint(stack.Key), Vector3.one * 0.32f, _miner.position,
                    _miner.linearVelocity * 0.25f + UnityEngine.Random.insideUnitCircle * 0.9f, _miner.position, stack.Key, stack.Value);
            ReturnLostSource();
            Board("Кислород исчерпан. Груз остался на месте гибели");
            SaveRun();
        }
    }
}
