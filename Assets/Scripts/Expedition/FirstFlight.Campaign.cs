using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        private readonly SectorSilence _campaign = new();
        private SpriteRenderer _sourceLight;
        private Sprite _sourceSprite;
        private bool _structureAnnounced;
        internal bool StationPowered => _campaign.Current != SectorSilence.Chapter.Generator;
        private bool ReceiverOnline => _campaign.ReceiverReady;
        private bool NearSource => !Cargo.OnBoard && !InsideStation && !_climbing && _sourceLight &&
            Vector2.Distance(_miner.position, _sourceLight.transform.position) < 1.45f;

        internal string ChapterTitle => _campaign.Current switch
        {
            SectorSilence.Chapter.Generator => "1. Холодный старт",
            SectorSilence.Chapter.Capital => "2. Первый капитал",
            SectorSilence.Chapter.Recovery => "3. Тяжёлая промышленность",
            SectorSilence.Chapter.Radar => "4. Неизвестный сигнал",
            SectorSilence.Chapter.Signal => "5. Под поверхностью",
            _ => "Молчание сектора завершено"
        };

        internal string CampaignObjective => _campaign.Current switch
        {
            SectorSilence.Chapter.Generator => "Соберите блок питания и запустите генератор в терминале",
            SectorSilence.Chapter.Capital => "Сдайте пробную партию и купите бур на вкладке «Ремонт»",
            SectorSilence.Chapter.Recovery => !ReceiverOnline ? "Соберите крепление и восстановите приёмку" :
                !Contract.Reinforced ? "Купите усиленный трос в терминале" :
                Tow && Tow.IsContractSample ? "Доставьте К-17 к платформе и сдайте клавишей G" : "Возьмите К-17 на трос и доставьте на станцию",
            SectorSilence.Chapter.Radar => _campaign.Surveyed ? "Изготовьте оптику и блок питания. Запустите радар" :
                "Просканируйте отмеченный кристаллоид клавишей C",
            SectorSilence.Chapter.Signal => _campaign.CarryingSource ? "Доставьте источник и подключите его в терминале" :
                "Летите на сигнал. Вскройте внешнюю оболочку со стороны метки",
            _ => "Радар обнаружил новые сигналы. Свободный режим"
        };

        internal (Vector2 point, string title)? CampaignBeacon
        {
            get
            {
                int site = CampaignSite;
                if (site == 0) return null;
                Asteroid body = _field.CampaignBody(site);
                if (!body) return null;
                Vector2 point = _field.PositionOf(body);
                if (site == OreField.SignalSite && body.isActiveAndEnabled)
                    point = body.transform.TransformPoint(_structureAnnounced ? OreField.SourceRoom : new Vector2(-10, 0));
                return (point, body.DisplayName);
            }
        }

        private int CampaignSite => _campaign.Current switch
        {
            SectorSilence.Chapter.Generator or SectorSilence.Chapter.Capital or SectorSilence.Chapter.Recovery => OreField.RepairSite,
            SectorSilence.Chapter.Radar => OreField.CrystalSite,
            SectorSilence.Chapter.Signal when !_campaign.CarryingSource => OreField.SignalSite,
            _ => 0
        };

        private void PrepareCampaign()
        {
            if (_campaign.Current == SectorSilence.Chapter.Recovery && ReceiverOnline && !Contract.Completed)
            {
                _acceptedJobs |= SampleJobBit;
                _trackedJobs |= SampleJobBit;
            }
            _port.SetCampaignLights(StationPowered, ReceiverOnline, _campaign.Current >= SectorSilence.Chapter.Signal);
            RefreshCampaignSite();
        }

        private void RefreshCampaignSite()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.CampaignSite.Auto();
#endif
            if (_campaign.Current == SectorSilence.Chapter.Recovery && ReceiverOnline && !Contract.Completed)
                _field.EnsureContractSample();
            int site = CampaignSite;
            if (site == 0) return;
            Asteroid body = _field.EnsureCampaignBody(site);
            if (site != OreField.SignalSite || _sourceLight) return;
            if (!_sourceSprite)
                _sourceSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1);
            var root = new GameObject("Неизвестный источник энергии", typeof(SpriteRenderer));
            root.transform.SetParent(body.transform, false);
            root.transform.localPosition = OreField.SourceRoom;
            root.transform.localRotation = Quaternion.Euler(0, 0, 45);
            root.transform.localScale = Vector2.one * 0.58f;
            _sourceLight = root.GetComponent<SpriteRenderer>();
            _sourceLight.sprite = _sourceSprite;
            _sourceLight.color = new Color(0.48f, 1f, 0.82f);
            _sourceLight.sortingOrder = 3;
            _sourceLight.enabled = false;
        }

        private void UpdateCampaignDiscovery()
        {
            if (!_sourceLight || _campaign.CarryingSource || Cargo.OnBoard || InsideStation) return;
            Vector2 point = _sourceLight.transform.position;
            if (Vector2.Distance(point, _miner.position) > 4f ||
                Physics2D.Linecast(_miner.position, point, _field.RockMask).collider) return;
            _sourceLight.enabled = true;
            if (_structureAnnounced) return;
            _structureAnnounced = true;
            Notify("Обнаружена искусственная структура. Источник активен");
            _effects.Play(FlightSounds.Cue.Scan);
        }

        private bool TryTakeSource()
        {
            if (!NearSource || Physics2D.Linecast(_miner.position, _sourceLight.transform.position, _field.RockMask).collider)
                return false;
            _campaign.RecoverSource();
            Destroy(_sourceLight.gameObject);
            _sourceLight = null;
            Notify("Источник поднят. Вернитесь к терминалу станции");
            _effects.Play(FlightSounds.Cue.Pickup);
            SaveRun();
            return true;
        }

        private void ReturnLostSource()
        {
            if (!_campaign.CarryingSource) return;
            _campaign.DropSource();
            _structureAnnounced = false;
            RefreshCampaignSite();
        }

        private void AdvanceCampaign(SectorSilence.Milestone milestone, string message)
        {
            if (!_campaign.Advance(milestone)) return;
            PrepareCampaign();
            Notify(message);
            _effects.Play(FlightSounds.Cue.Pickup);
            SaveRun();
        }

        private AssignmentRow[] CampaignEntries()
        {
            var rows = new List<AssignmentRow>();
            switch (_campaign.Current)
            {
                case SectorSilence.Chapter.Generator:
                    Component(0);
                    Recipe("Запустить генератор", SectorSilence.Generator, null, () =>
                    {
                        Cargo.AddCredits(35);
                        AdvanceCampaign(SectorSilence.Milestone.PowerRestored, "Питание восстановлено. Торговля открыта");
                    });
                    break;
                case SectorSilence.Chapter.Capital:
                    rows.Add(new AssignmentRow("Бур", $"Цена {RecoveryContract.GearPrice(RecoveryContract.Gear.Drill)} кр. · в полёте нажмите 2",
                        "Купить", () =>
                        {
                            if (!Contract.TryBuyDrill(Cargo)) { Notify("Недостаточно кредитов"); return; }
                            AdvanceCampaign(SectorSilence.Milestone.DrillPurchased, "Бур получен. Следующая задача — приёмка");
                        }, false));
                    break;
                case SectorSilence.Chapter.Recovery:
                    if (!ReceiverOnline)
                    {
                        Component(1);
                        Recipe("Восстановить приёмку", SectorSilence.Receiver, null, () =>
                        {
                            _campaign.RestoreReceiver();
                            PrepareCampaign();
                            Notify("Приёмка работает. Контракт К-17 принят");
                            SaveRun();
                        });
                    }
                    else
                    {
                        rows.Add(new AssignmentRow("Образец К-17", CampaignObjective,
                            Contract.Reinforced ? "В работе" : "Купить трос", Contract.Reinforced ? null : () =>
                            {
                                if (!Contract.TryBuyReinforcement(Cargo)) { Notify("Недостаточно кредитов"); return; }
                                SaveRun();
                            }, false));
                    }
                    break;
                case SectorSilence.Chapter.Radar:
                    Component(0);
                    Component(2);
                    Recipe("Запустить радар", SectorSilence.Radar, null,
                        () => AdvanceCampaign(SectorSilence.Milestone.RadarRestored, "Радар зарегистрировал неизвестный сигнал"),
                        _campaign.Surveyed);
                    break;
                case SectorSilence.Chapter.Signal:
                    rows.Add(new AssignmentRow("Неизвестный источник", CampaignObjective,
                        "Подключить", _campaign.CarryingSource ? () =>
                            AdvanceCampaign(SectorSilence.Milestone.SourceInstalled, "Источник активен. В центре сектора обнаружен мощный сигнал") : null,
                        false));
                    break;
            }
            return rows.ToArray();

            void Component(int index)
            {
                var recipe = SectorSilence.Components[index];
                Recipe(recipe.product.Name, recipe.ingredients, recipe.product, SaveCampaignCraft);
            }

            void Recipe(string title, (string id, string name, int count)[] ingredients, CargoKind? product,
                System.Action complete, bool unlocked = true)
            {
                var detail = new List<string>();
                bool available = unlocked;
                foreach (var ingredient in ingredients)
                {
                    int count = Cargo.AvailableForRecipe(ingredient.id, _parking.AtStation);
                    detail.Add($"{ingredient.name} {count}/{ingredient.count}");
                    available &= count >= ingredient.count;
                }
                if (!unlocked) detail.Add("сначала разведка");
                rows.Add(new AssignmentRow(title, string.Join("  ·  ", detail), available ? product.HasValue ? "Собрать" : "Установить" : "Требуются детали",
                    available ? () =>
                    {
                        if (Cargo.TryCraft(ingredients, _parking.AtStation, product)) complete();
                        else Notify("Освободите место на складе");
                    } : null, false));
            }
        }

        private void SaveCampaignCraft()
        {
            Notify("Компонент изготовлен и помещён на склад");
            SaveRun();
        }

        private (Vector2 point, string label)[] CampaignMap()
        {
            if (_campaign.Current < SectorSilence.Chapter.Signal) return System.Array.Empty<(Vector2, string)>();
            if (_campaign.Current == SectorSilence.Chapter.Finished)
                return new[] { (_port.Dock, "Станция"), (Vector2.zero, "Сильный сигнал"),
                    (new Vector2(94, -58), "Сигнал"), (new Vector2(-97, 48), "Сигнал"),
                    (new Vector2(-60, -92), "Сигнал"), (new Vector2(72, 94), "Сигнал") };
            Asteroid body = _field.CampaignBody(OreField.SignalSite);
            return body ? new[] { (_port.Dock, "Станция"), (_field.PositionOf(body), "Неизвестный сигнал") } :
                new[] { (_port.Dock, "Станция") };
        }
    }
}
