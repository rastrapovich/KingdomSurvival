using System;
using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.ArtAssets.Editor;
using KingdomSurvival.BattlefieldDatabase;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace KingdomSurvival.LocationRendering.Editor
{
    // ПР-12М: вкладка «Свет» окна «База локаций» — общий свет (улица / под
    // крышей), солнце и тени, тени людей, все источники места с полным
    // набором 2D-света Unity, обработка кадра, готовые настройки.
    public sealed partial class LocationDatabaseWindow
    {
        private void BuildLightSettings(LocalLocationDefinition location)
        {
            LocationVisualDefinition visual = Visual;
            if (visual == null)
            {
                Help("Для света нужна художественная сборка места.");
                AddButton(settings, "Добавить сборку и свет", () => Change(() => database.visuals.Add(new LocationVisualDefinition { LocationId = selectedId }), true));
                return;
            }

            LocationSky sky = new LocationSky(visual, database.worldLighting);
            Heading("Готовые настройки");
            VisualElement presets = Row();
            foreach (LocationLightPreset preset in LocationLightPresets.All)
                AddButton(presets, preset.Name, () => Change(() => preset.Apply(visual, sky), true));
            Help(sky.IsWorld
                ? "Готовая настройка меняет «улица / под крышей» этого места и ОБЩЕЕ небо мира (все места с общим светом). Источники и предметы не трогает."
                : "Готовая настройка меняет «улица / под крышей» и своё небо этого места. Источники и предметы не трогает.");

            Heading("Предпросмотр");
            UnityEngine.UIElements.Toggle compare = new UnityEngine.UIElements.Toggle("Сравнить сутки (утро, день, вечер, ночь)") { value = compareDay };
            compare.RegisterValueChangedCallback(evt => compareDay = evt.newValue); settings.Add(compare);
            UnityEngine.UIElements.Toggle lights = new UnityEngine.UIElements.Toggle("Показывать источники и солнце") { value = showLights };
            lights.RegisterValueChangedCallback(evt => showLights = evt.newValue); settings.Add(lights);

            Heading("Общий свет");
            Choice("Где место", new List<LocationLightingMode> { LocationLightingMode.Outdoor, LocationLightingMode.Indoor },
                mode => mode == LocationLightingMode.Outdoor ? "Улица — свет по суткам, солнце" : "Под крышей — постоянный свет",
                visual.Lighting, mode => visual.Lighting = mode);
            if (visual.Lighting == LocationLightingMode.Indoor)
            {
                ColorField("Цвет", visual.IndoorColor, value => visual.IndoorColor = value);
                Number("Яркость", visual.IndoorIntensity, 0, 2, value => visual.IndoorIntensity = value);
                Help("Под крышей нет солнечных теней и смены суток; свет дают источники (огонь, вход, щели).");
            }
            Heading("Небо: сутки, солнце, тени, обработка кадра");
            Choice("Чьё небо", new List<bool> { true, false }, world => world ? "Общий свет мира (все места)" : "Свой для этого места",
                visual.UseWorldLighting, world =>
                {
                    // Своё небо начинается с копии общего: вид места не прыгает.
                    if (!world && visual.UseWorldLighting) LocationSky.CopyWorldToOwn(database.worldLighting, visual);
                    visual.UseWorldLighting = world;
                });
            if (sky.IsWorld)
                Help("Правки неба ниже меняют все места с общим светом мира. Солнце в мире одно — тени во всех местах совпадают по времени.");
            else
                AddButton(settings, "Скопировать общий свет мира сюда", () => Change(() => LocationSky.CopyWorldToOwn(database.worldLighting, visual), true));
            if (visual.Lighting == LocationLightingMode.Outdoor)
            {
                LocationDaylight daylight = sky.Daylight;
                Number("Общая яркость", daylight.Intensity, 0, 2, value => daylight.Intensity = value);
                CurveField curve = new CurveField("Яркость за сутки") { value = daylight.Brightness };
                curve.RegisterValueChangedCallback(evt => Change(() => daylight.Brightness = evt.newValue)); settings.Add(curve);
                GradientField gradient = new GradientField("Цвет за сутки") { value = daylight.Color };
                gradient.RegisterValueChangedCallback(evt => Change(() => daylight.Color = evt.newValue)); settings.Add(gradient);

                Heading("Солнце и тени");
                LocationSunDefinition sun = sky.Sun;
                Toggle("Солнечные тени", sun.Enabled, value => sun.Enabled = value);
                Number("Восход (час)", sun.Sunrise, 0, 24, value => sun.Sunrise = value);
                Number("Закат (час)", sun.Sunset, 0, 24, value => sun.Sunset = value);
                Number("Тень утром (угол)", sun.MorningAngle, 0, 360, value => sun.MorningAngle = value,
                    "Куда ложится тень на восходе: 0 — вправо, 90 — вверх (от зрителя), 180 — влево, 270 — вниз.");
                Number("Тень вечером (угол)", sun.EveningAngle, 0, 360, value => sun.EveningAngle = value);
                Number("Длина в полдень", sun.NoonLength, 0, 3, value => sun.NoonLength = value, "В долях высоты предмета.");
                Number("Длина на восходе и закате", sun.LowLength, 0, 5, value => sun.LowLength = value);
                Number("Темнота тени", sun.Opacity, 0, 1, value => sun.Opacity = value);
                Number("Мягкость края", sun.Softness, 0, 1, value => sun.Softness = value);
                ColorField("Цвет тени", sun.Color, value => sun.Color = value);
                Toggle("Лунные тени ночью", sun.MoonShadows, value => sun.MoonShadows = value, true);
                if (sun.MoonShadows)
                {
                    Number("Луна: угол тени", sun.MoonAngle, 0, 360, value => sun.MoonAngle = value);
                    Number("Луна: длина", sun.MoonLength, 0, 3, value => sun.MoonLength = value);
                    Number("Луна: темнота", sun.MoonOpacity, 0, 1, value => sun.MoonOpacity = value);
                }
                Help("Направление и длина тени в текущий час видны стрелкой в левом верхнем углу предпросмотра.");
            }

            Heading("Стиль теней");
            Toggle("Люди отбрасывают тени (солнце и огонь)", sky.PeopleCastShadows, value => sky.PeopleCastShadows = value);
            Number("Длина тени людей (множитель)", sky.PeopleShadowLength, 0, 3, value => sky.PeopleShadowLength = value);
            LocationShadowStyle style = sky.ShadowStyle;
            Help("Тень от солнца и огня — силуэт: верен, пока свет спереди или сзади, и плавно гаснет, когда свет уходит вбок (плоский рисунок сбоку дал бы линию).");
            Number("Силуэт исчезает: свет сбоку ближе, чем (°)", style.SilhouetteHiddenBelow, 0, 90, value => style.SilhouetteHiddenBelow = value,
                "0° — свет строго сбоку, 90° — строго спереди или сзади. Ближе к боку силуэт плоского рисунка сплющивается в линию, поэтому его нет.");
            Number("Силуэт виден полностью от (°)", style.SilhouetteFullAbove, 0, 90, value => style.SilhouetteFullAbove = value,
                "Между двумя углами силуэт плавно проявляется.");
            Toggle("Силуэт при свете сзади (тень к зрителю)", style.SilhouetteBehind, value => style.SilhouetteBehind = value);
            Number("Темнота силуэта (множитель)", style.SilhouetteOpacity, 0, 2, value => style.SilhouetteOpacity = value);
            Number("Огонь перекрывает: низ людей (доля высоты)", style.FireBlockPeople, .05f, 1, value => style.FireBlockPeople = value,
                "Тень от огня идёт только от нижней части рисунка — той, которой человек стоит на земле: между ногами свет проходит дальше, под руками светло. 1 — весь рисунок.");
            Number("Огонь перекрывает: низ предметов (доля высоты)", style.FireBlockObjects, .05f, 1, value => style.FireBlockObjects = value,
                "У дерева — ствол без кроны, у ящика — почти весь.");
            Number("Окклюзия в тени: сила", style.Occlusion, 0, 1, value => style.Occlusion = value,
                "Затемнение земли по контуру основания предмета (у людей нет), сдвинутое в его тень (от огня, иначе по солнцу), " +
                "и низа самого рисунка со стороны тени. 0 — нет.");
            Number("Окклюзия в тени: радиус (ед. мира)", style.OcclusionRadius, .02f, 2, value => style.OcclusionRadius = value,
                "На сколько затемнение расходится от основания по земле.");
            Number("Окклюзия в тени: размытие (ед. мира)", style.OcclusionBlur, 0, 1, value => style.OcclusionBlur = value,
                "Смягчает форму основания: углы прямоугольника и ступеньки основания кистью. 0 — точно по контуру.");
            Number("Окклюзия: смещение в тень (доля)", style.OcclusionShift, 0, 1, value => style.OcclusionShift = value,
                "0 — пятно ровно вокруг основания, в том числе перед предметом (не кажется «приклеенным»); 1 — целиком в сторону тени.");
            ColorField("Цвет теней и окклюзии", style.OcclusionColor, value => style.OcclusionColor = value);
            settings[settings.childCount - 1].tooltip = "К какому цвету темнеют тени и окклюзия на земле и предметах. Чёрный — просто темнее фона (цвет сохраняется); " +
                                                        "тёмно-синий — прохладная ночная тень, тёмно-коричневый — тёплая.";
            Number("Окклюзия на предмете: сила (доля)", style.OcclusionOnObject, 0, 1, value => style.OcclusionOnObject = value,
                "Насколько темнеет низ самого предмета — доля от силы окклюзии. 0 — только земля.");
            Number("Окклюзия на предмете: высота (доля рисунка)", style.OcclusionObjectHeight, .05f, 1, value => style.OcclusionObjectHeight = value,
                "На какую долю высоты рисунка затемнение поднимается от его нижнего края у земли (по контуру: у камня — по округлому низу).");
            AddButton(settings, "Стиль теней по умолчанию", () => Change(() => sky.ShadowStyle = new LocationShadowStyle(), true));

            Heading("Источники света");
            VisualElement add = Row();
            AddButton(add, "+ Источник", () => AddLightSource("Источник света", LocationLightShape.Point));
            AddButton(add, "+ Конус", () => AddLightSource("Конус света", LocationLightShape.Spot));
            AddButton(add, "+ Свет формы", () => AddLightSource("Свет формы", LocationLightShape.Freeform));
            AddButton(add, "+ Свет-рисунок", () => AddLightSource("Свет-рисунок", LocationLightShape.Sprite));
            AddButton(add, "+ Костёр", () => AddArtObject(null, LocationPlaceholder.Fire));
            foreach (LocationVisualObject item in visual.Objects.Where(item => item.Light.Enabled || item.LightOnly))
                SelectButton(Kind.Art, item.Id, (item.LightOnly ? "☀ " : "▣ ") + item.Name + " · " + ShapeName(item.Light.Shape) +
                                                (item.Light.NormalMaps ? "" : " · без нормалей"));
            List<LocationVisualObject> withoutNormals = visual.Objects.Where(item => item.Light.Enabled && !item.Light.NormalMaps).ToList();
            if (withoutNormals.Count > 0)
            {
                Help("Источников без «Карт нормалей»: " + withoutNormals.Count + ". Их свет ложится на предметы ровно, нормали не видны.");
                AddButton(settings, "Карты нормалей у всех источников места", () => Change(() =>
                {
                    foreach (LocationVisualObject item in withoutNormals)
                    {
                        item.Light.NormalMaps = true;
                        item.Light.NormalMapsAccurate = true;
                    }
                }, true));
            }
            LocationVisualObject selected = ArtObject;
            if (selected != null && (selected.Light.Enabled || selected.LightOnly))
            {
                Heading(selected.Name);
                Text("Название", selected.Name, value => selected.Name = value);
                LightEditor(selected);
                AddButton(settings, "Удалить", () => Change(() => { visual.Objects.Remove(selected); selectedKind = Kind.None; }, true));
            }

            BuildEdgeShadeSettings(visual);
            BuildPostPointer(sky.Post);
        }

        // Затемнение краёв и углов самого места — поверх всего, привязано к рисунку места.
        private void BuildEdgeShadeSettings(LocationVisualDefinition visual)
        {
            LocationEdgeShade edge = visual.EdgeShade ??= new LocationEdgeShade();
            Heading("Затемнение краёв места");
            Toggle("Включено", edge.Enabled, value => edge.Enabled = value, true);
            if (!edge.Enabled)
            {
                Help("Края и углы этого места темнеют поверх всего — земли, предметов, людей. В отличие от «Затемнения краёв» обработки кадра, привязано к месту, а не к экрану: камера едет — края поляны остаются тёмными.");
                return;
            }
            Number("Сила", edge.Intensity, 0, 1, value => edge.Intensity = value, "0 — нет, 1 — у самого края цвет затемнения целиком.");
            Number("Ширина", edge.Width, .01f, 1, value => edge.Width = value, "Насколько далеко от края заходит затемнение — доля половины меньшей стороны места.");
            Number("Скругление углов", edge.Roundness, 0, 1, value => edge.Roundness = value, "0 — затемнение ровной рамкой, 1 — углы сильно скруглены и темнее.");
            Number("Прижатость к краю", edge.Softness, 0, 1, value => edge.Softness = value, "0 — темнеет равномерно от середины полосы, 1 — тьма прижата к самому краю.");
            ColorField("Цвет", edge.Color, value => edge.Color = value);
            Number("Сверху", edge.Top, 0, 1, value => edge.Top = value, "Сила у верхнего края (1 — как задано, 0 — без затемнения).");
            Number("Снизу", edge.Bottom, 0, 1, value => edge.Bottom = value);
            Number("Слева", edge.Left, 0, 1, value => edge.Left = value);
            Number("Справа", edge.Right, 0, 1, value => edge.Right = value);
        }

        private VisualElement Row()
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            settings.Add(row);
            return row;
        }

        private static string ShapeName(LocationLightShape shape)
        {
            switch (shape)
            {
                case LocationLightShape.Spot: return "конус";
                case LocationLightShape.Freeform: return "своя форма";
                case LocationLightShape.Sprite: return "свет-рисунок";
                default: return "точка";
            }
        }

        private void AddLightSource(string name, LocationLightShape shape)
        {
            LocalLocationDefinition location = Location;
            if (Visual == null) return;
            Change(() =>
            {
                LocationVisualObject item = new LocationVisualObject
                {
                    Name = name, LightOnly = true, ProjectsShadow = false,
                    Position = LocationVisualGeometry.ToNormalized(location, viewCenter)
                };
                item.Light.Enabled = true;
                item.Light.Shape = shape;
                item.Light.Color = new Color(1f, .9f, .75f);
                item.Light.Animation = LocationLightAnimation.None;
                Visual.Objects.Add(item);
                selectedKind = Kind.Art; selectedElementId = item.Id;
            }, true);
        }

        // Все настройки источника — для предмета и для «только света».
        private void LightEditor(LocationVisualObject owner)
        {
            LocationLightDefinition light = owner.Light;
            Toggle("Источник включён", light.Enabled, value => light.Enabled = value, true);
            if (!light.Enabled) return;
            Choice("Вид", new List<LocationLightShape> { LocationLightShape.Point, LocationLightShape.Spot, LocationLightShape.Freeform, LocationLightShape.Sprite },
                ShapeName, light.Shape, value => light.Shape = value);
            ColorField("Цвет", light.Color, value => light.Color = value);
            Number("Яркость", light.Intensity, 0, 5, value => light.Intensity = value);
            Toggle("Карты нормалей", light.NormalMaps, value => light.NormalMaps = value, true);
            if (light.NormalMaps)
            {
                Number("Расстояние для нормалей", light.NormalMapDistance, .1f, 10, value => light.NormalMapDistance = value,
                    "Меньше — резче рельеф и сильнее светотень; больше — мягче, ровнее.");
                Toggle("Точный расчёт нормалей", light.NormalMapsAccurate, value => light.NormalMapsAccurate = value);
            }
            else Help("Без «Карт нормалей» свет ложится на предметы и фигуры ровно, их нормали не используются.");
            switch (light.Shape)
            {
                case LocationLightShape.Spot:
                    Number("Радиус", light.Radius, .1f, 15, value => light.Radius = value);
                    Number("Мягкость к краю", light.Softness, 0, 1, value => light.Softness = value);
                    Number("Направление (угол)", light.Direction, 0, 360, value => light.Direction = value, "0 — вправо, 90 — вверх, 270 — вниз.");
                    Number("Ширина конуса", light.OuterAngle, 1, 360, value => light.OuterAngle = value);
                    Number("Яркая середина", light.InnerAngle, 0, 360, value => light.InnerAngle = value);
                    break;
                case LocationLightShape.Freeform:
                    Number("Мягкость края", light.FreeformFalloff, 0, 3, value => light.FreeformFalloff = value);
                    AddButton(settings, "Править форму мышью", () => SetTool(Tool.LightShape));
                    AddButton(settings, "Сбросить форму", () => Change(() => light.FreeformPoints = new LocationLightDefinition().FreeformPoints));
                    Help("Инструмент «Форма света»: тянуть точку — переместить, клик у края — добавить точку, Shift+клик — удалить точку.");
                    break;
                case LocationLightShape.Sprite:
                    SpriteField("Рисунок света", light.Cookie, value => light.Cookie = value);
                    Vector2Field size = new Vector2Field("Размер (единицы мира)") { value = light.CookieSize };
                    size.RegisterValueChangedCallback(evt => Change(() => light.CookieSize = Vector2.Max(new Vector2(.1f, .1f), evt.newValue))); settings.Add(size);
                    Help("Свет-рисунок: пятна сквозь листву, решётка, свет из окна. Светлое — свет, тёмное — тень.");
                    break;
                default:
                    Number("Радиус", light.Radius, .1f, 15, value => light.Radius = value);
                    Number("Мягкость к краю", light.Softness, 0, 1, value => light.Softness = value);
                    break;
            }
            Number("Резкость спада", light.Falloff, 0, 1, value => light.Falloff = value);
            Vector2Field offset = new Vector2Field("Смещение источника") { value = light.Offset };
            offset.RegisterValueChangedCallback(evt => Change(() => light.Offset = evt.newValue)); settings.Add(offset);

            Heading("Жизнь огня");
            Choice("Как меняется", new List<LocationLightAnimation> { LocationLightAnimation.None, LocationLightAnimation.Flicker, LocationLightAnimation.Pulse, LocationLightAnimation.Strobe },
                AnimationName, light.Animation, value => light.Animation = value);
            if (light.Animation != LocationLightAnimation.None)
            {
                Number("Сила", light.Flicker, 0, .6f, value => light.Flicker = value);
                Number("Скорость", light.AnimationSpeed, .05f, 10, value => light.AnimationSpeed = value);
            }
            Number("Дрожание точки света (размах)", light.Wander, 0, .5f, value => light.Wander = value,
                "Точка огня слегка хаотично гуляет — вместе с ней ходят свет и тени. В единицах мира; 0 — неподвижна. Для костра — 0,03–0,08.");
            Number("Дрожание по вертикали (доля)", light.WanderVertical, 0, 1.5f, value => light.WanderVertical = value);
            Number("Скорость дрожания", light.WanderSpeed, .05f, 10, value => light.WanderSpeed = value);
            Toggle("По расписанию", light.NightOnly, value => light.NightOnly = value, true);
            if (light.NightOnly)
            {
                Number("Включить в", light.StartsAt, 0, 24, value => light.StartsAt = value);
                Number("Выключить в", light.EndsAt, 0, 24, value => light.EndsAt = value);
            }

            Heading("Тени от этого света");
            if (!owner.LightOnly)
            {
                Toggle("Своя тень предмета во все стороны (костёр, лампа)", light.OwnRadialShadow, value => light.OwnRadialShadow = value, true);
                if (light.OwnRadialShadow)
                {
                    Number("Длина своей тени", light.OwnShadowLength, 0, 1.5f, value => light.OwnShadowLength = value,
                        "Насколько силуэт предмета расходится от огня (доля размера предмета).");
                    Number("Темнота своей тени", light.OwnShadowOpacity, 0, 1, value => light.OwnShadowOpacity = value);
                }
            }
            Toggle("Тени предметов и людей (по контуру, до края света)", light.Shadows, value => light.Shadows = value, true);
            if (light.Shadows)
            {
                Help("Тень перекрывает свет целиком (без светлого ореола у предмета). Глубина тени — «Окклюзия в тени» в стиле теней.");
                Number("Мягкость края", light.ShadowSoftness, 0, 1, value => light.ShadowSoftness = value);
                Number("Мягкость вдали", light.ShadowSoftnessFalloff, 0, 1, value => light.ShadowSoftnessFalloff = value);
            }

            Heading("Тонкая настройка");
            Toggle("Свечение воздуха", light.Volumetric, value => light.Volumetric = value, true);
            if (light.Volumetric)
            {
                Number("Сила свечения", light.VolumeIntensity, 0, 1, value => light.VolumeIntensity = value);
                Toggle("Тени в свечении", light.VolumetricShadows, value => light.VolumetricShadows = value);
                Number("Темнота теней в свечении", light.VolumeShadowIntensity, 0, 1, value => light.VolumeShadowIntensity = value);
            }
            Choice("Смешивание (стиль рендерера 2D)", new List<int> { 0, 1, 2, 3 }, index => index == 0 ? "0 — обычный" : index.ToString(),
                light.BlendStyle, value => light.BlendStyle = value);
            Toggle("Перекрывать другие источники (не складывать)", light.AlphaOverlap, value => light.AlphaOverlap = value);
            Integer("Порядок источника", light.Order, value => light.Order = value);
        }

        private static string AnimationName(LocationLightAnimation value)
        {
            switch (value)
            {
                case LocationLightAnimation.Flicker: return "Мерцает";
                case LocationLightAnimation.Pulse: return "Пульсирует";
                case LocationLightAnimation.Strobe: return "Вспыхивает";
                default: return "Ровно";
            }
        }

        // Обработка кадра — своя вкладка «Кадр» и окно «Обработка кадра»;
        // во вкладке «Свет» — только ссылка на них.
        private void BuildPostPointer(LocationPostEffects post)
        {
            Heading("Обработка кадра");
            Help((post != null && post.Enabled ? "Включена. " : "Выключена. ") +
                 "Цвет дня и ночи, свечение, виньетка, зерно, тон и LUT, холст, эффекты рисунков, атмосфера и сглаживание — на вкладке «Кадр» или в отдельном окне.");
            VisualElement row = Row();
            AddButton(row, "Вкладка «Кадр»", () => { tab = Tab.Frame; BuildSettings(); });
            AddButton(row, "Окно «Обработка кадра» ↗", () => FrameStyleWindow.Open(selectedId));
        }

        // ПР-12М: вкладка «Кадр» — та же панель, что в окне «Обработка кадра»
        // (FrameEffectsEditor), с предпросмотром этого окна.
        private void BuildFrameSettings(LocalLocationDefinition location)
        {
            LocationVisualDefinition visual = Visual;
            if (visual == null)
            {
                Help("Для обработки кадра нужна художественная сборка места.");
                AddButton(settings, "Добавить сборку", () => Change(() => database.visuals.Add(new LocationVisualDefinition { LocationId = selectedId }), true));
                return;
            }
            Heading("Обработка кадра");
            FrameEffectsEditor editor = new FrameEffectsEditor
            {
                Database = database,
                Visual = visual,
                PlaceName = location.DisplayName,
                Change = ChangeFrame,
                Rebuild = BuildSettings,
                Pulse = strength => renderer?.Pulse(strength),
                OpenWindow = () => FrameStyleWindow.Open(selectedId),
                CurrentHour = () => hour,
                SetHour = value => { hour = value; cycle = false; },
                ViewCenter = () => viewCenter,
                SetViewCenter = value => viewCenter = value,
                TestTransition = TestFrameTransition,
                Hit = strength => renderer?.HitEffects(strength),
                TestState = name => FrameStateTest.Run(renderer, name)
            };
            settings.Add(editor.Build());
        }


        // Проверка перехода к стилю на предпросмотре: туда, пауза, назад.
        private void TestFrameTransition(LocationPostEffects target, float seconds)
        {
            LocationWorldRenderer shown = renderer;
            if (shown == null || target == null) return;
            shown.TransitionTo(target, seconds);
            double back = EditorApplication.timeSinceStartup + seconds + 1.2;
            void Wait()
            {
                if (EditorApplication.timeSinceStartup < back) return;
                EditorApplication.update -= Wait;
                if (renderer == shown) shown.EndTransition(seconds);
            }
            EditorApplication.update += Wait;
        }
        // Правка обработки кадра: без пересборки места, если набор материалов
        // рисунков (эффекты рисунков) не сменился — остальное видно сразу.
        private void ChangeFrame(Action action, bool refreshSettings)
        {
            Undo.RecordObject(database, "Обработка кадра");
            action();
            EditorUtility.SetDirty(database);
            saveAt = EditorApplication.timeSinceStartup + .5;
            if (renderer != null && renderer.BuiltSpriteStructure != renderer.CurrentSpriteStructure)
                RequestRebuild();
            if (refreshSettings) BuildSettings();
        }

        // Карта нормалей подключается к рисунку как вторая текстура
        // (_NormalMap) в настройках импорта — так её видит 2D-свет Unity.
        private void NormalMapField(string label, Sprite sprite, Texture2D value, Action<Texture2D> set)
        {
            ObjectField field = new ObjectField(label) { objectType = typeof(Texture2D), allowSceneObjects = false, value = value };
            void Apply(Texture2D normal)
            {
                Change(() => set(normal));
                status.text = SpriteNormalMaps.Assign(sprite, normal, out string message)
                    ? (normal != null ? "Карта нормалей подключена к рисунку." : "Карта нормалей снята.")
                    : message;
            }
            field.RegisterValueChangedCallback(evt => Apply(evt.newValue as Texture2D));
            // Рисунки — перетаскиванием: файл PNG с диска копируется в проект
            // и импортируется как карта нормалей (объекты Project принимает само поле).
            field.tooltip = "Перетащите текстуру из Project или PNG с диска.";
            string DraggedFile() => (DragAndDrop.objectReferences == null || DragAndDrop.objectReferences.Length == 0)
                ? (DragAndDrop.paths ?? Array.Empty<string>()).FirstOrDefault(path => FrameTextureDrop.IsImageFile(path))
                : null;
            field.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (DraggedFile() == null) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            field.RegisterCallback<DragPerformEvent>(evt =>
            {
                string file = DraggedFile();
                if (file == null) return;
                DragAndDrop.AcceptDrag();
                evt.StopImmediatePropagation();
                Texture2D normal = ImportNormalTexture(file);
                if (normal == null) { status.text = "Не удалось загрузить " + file; return; }
                field.SetValueWithoutNotify(normal);
                Apply(normal);
            }, TrickleDown.TrickleDown);
            settings.Add(field);
            // PNG с компьютера: копия в проект, импорт как Normal map.
            VisualElement row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(new Button(() =>
            {
                string path = EditorUtility.OpenFilePanel("Карта нормалей (PNG)", "", "png");
                if (string.IsNullOrEmpty(path)) return;
                Texture2D normal = ImportNormalTexture(path);
                if (normal == null) { status.text = "Не удалось загрузить " + path; return; }
                field.SetValueWithoutNotify(normal);
                Apply(normal);
            }) { text = "Загрузить нормаль…", tooltip = "PNG карты нормалей с компьютера: копируется в проект и подключается к рисунку" });
            if (value != null) row.Add(new Button(() => { field.SetValueWithoutNotify(null); Apply(null); }) { text = "Снять" });
            settings.Add(row);
            if (sprite == null)
                settings.Add(new HelpBox("Нормали подключаются к рисунку-спрайту; у технической заглушки их нет.", HelpBoxMessageType.None));
        }

        // ------------------------------------------------------------------
        // Предпросмотр света: источники, конусы, формы, стрелка солнца
        // ------------------------------------------------------------------

        private void DrawLightOverlays(Rect frame, Vector2 shift)
        {
            if (!showLights || Visual == null || renderer == null) return;
            LocalLocationDefinition location = Location;
            float scale = frame.height / ViewHeight * LocationVisualGeometry.PixelsPerUnit;
            foreach (LocationVisualObject item in Visual.Objects)
            {
                if (item.Hidden || !item.Light.Enabled) continue;
                LocationLightDefinition light = item.Light;
                Vector2 anchor = ToGui(frame, LocationVisualGeometry.ToPixel(location, item.Position)) + shift;
                Vector2 source = anchor + new Vector2(light.Offset.x, -light.Offset.y) * scale;
                bool selected = selectedKind == Kind.Art && selectedElementId == item.Id;
                Color color = new Color(light.Color.r, light.Color.g, light.Color.b, selected ? .95f : .55f);
                Handles.color = color;
                switch (light.Shape)
                {
                    case LocationLightShape.Spot:
                        float from = light.Direction - light.OuterAngle / 2;
                        Vector3 start = new Vector3(Mathf.Cos(from * Mathf.Deg2Rad), -Mathf.Sin(from * Mathf.Deg2Rad));
                        Handles.DrawWireArc(source, Vector3.back, start, light.OuterAngle, light.Radius * scale);
                        Handles.DrawLine(source, source + (Vector2)(start * light.Radius * scale));
                        float to = (light.Direction + light.OuterAngle / 2) * Mathf.Deg2Rad;
                        Handles.DrawLine(source, source + new Vector2(Mathf.Cos(to), -Mathf.Sin(to)) * light.Radius * scale);
                        break;
                    case LocationLightShape.Freeform:
                        List<Vector3> points = light.FreeformPoints.Select(point => (Vector3)(source + new Vector2(point.x, -point.y) * scale)).ToList();
                        if (points.Count > 1)
                        {
                            points.Add(points[0]);
                            Handles.DrawPolyLine(points.ToArray());
                            if (selected && tool == Tool.LightShape)
                                foreach (Vector3 point in points) Handles.DrawSolidDisc(point, Vector3.forward, 4);
                        }
                        break;
                    case LocationLightShape.Sprite:
                        Vector2 size = light.CookieSize * scale;
                        Handles.DrawSolidRectangleWithOutline(new Rect(source - size / 2, size), Color.clear, color);
                        break;
                    default:
                        Handles.DrawWireDisc(source, Vector3.forward, light.Radius * scale);
                        Handles.DrawWireDisc(source, Vector3.forward, light.Radius * (1 - light.Softness) * scale);
                        break;
                }
                Handles.DrawSolidDisc(source, Vector3.forward, item.LightOnly ? 6 : 3);
                if (item.LightOnly)
                    GUI.Label(new Rect(source.x + 8, source.y - 9, 200, 18), item.Name, EditorStyles.miniBoldLabel);
            }

            // Стрелка солнца: куда и насколько длинно ложится тень в этот час.
            Rect compass = new Rect(frame.x + shift.x + 10, frame.y + shift.y + 10, 70, 70);
            EditorGUI.DrawRect(compass, new Color(0, 0, 0, .45f));
            Vector2 center = compass.center;
            Handles.color = new Color(1, 1, 1, .35f);
            Handles.DrawWireDisc(center, Vector3.forward, 30);
            string text;
            if (renderer.Indoor) text = "под крышей";
            else if (renderer.SunShadowOpacity <= .001f) text = "ночь";
            else
            {
                Vector2 vector = renderer.SunShadowVector;
                Handles.color = new Color(1, .85f, .4f);
                Vector2 tip = center + new Vector2(vector.x, -vector.y).normalized * Mathf.Min(30, 12 + vector.magnitude * 10);
                Handles.DrawLine(center, tip, 2);
                Handles.DrawSolidDisc(tip, Vector3.forward, 3);
                text = "тень ×" + vector.magnitude.ToString("0.0");
            }
            GUI.Label(new Rect(compass.x, compass.yMax - 16, compass.width, 16), text, EditorStyles.centeredGreyMiniLabel);
        }

        // Инструмент «Форма света»: перемещение, добавление и удаление точек.
        private void LightShapeMouseDown(LocalLocationDefinition location, Rect frame, Vector2 mouse, bool shift)
        {
            LocationVisualObject item = ArtObject;
            if (item == null || item.Light.Shape != LocationLightShape.Freeform) { status.text = "Выберите источник «своей формы»."; return; }
            List<Vector2> points = item.Light.FreeformPoints;
            Vector2 source = LightSourceGui(location, frame, item);
            float scale = frame.height / ViewHeight * LocationVisualGeometry.PixelsPerUnit;
            Vector2 Gui(Vector2 point) => source + new Vector2(point.x, -point.y) * scale;
            int nearest = -1; float best = 12;
            for (int i = 0; i < points.Count; i++)
            {
                float distance = Vector2.Distance(Gui(points[i]), mouse);
                if (distance < best) { best = distance; nearest = i; }
            }
            Undo.RecordObject(database, "Форма света");
            if (shift)
            {
                if (nearest >= 0 && points.Count > 3) points.RemoveAt(nearest);
                EditorUtility.SetDirty(database); RequestRebuild();
                return;
            }
            if (nearest < 0)
            {
                // Новая точка — в разрыв ближайшего края.
                int edge = 0; float edgeBest = float.MaxValue;
                for (int i = 0; i < points.Count; i++)
                {
                    Vector2 a = Gui(points[i]), b = Gui(points[(i + 1) % points.Count]);
                    float distance = HandleUtility.DistancePointToLineSegment(mouse, a, b);
                    if (distance < edgeBest) { edgeBest = distance; edge = i; }
                }
                Vector2 local = (mouse - source) / scale;
                points.Insert(edge + 1, new Vector2(local.x, -local.y));
                nearest = edge + 1;
            }
            dragVertex = nearest;
            dragging = true;
            EditorUtility.SetDirty(database);
        }

        private void LightShapeMouseDrag(LocalLocationDefinition location, Rect frame, Vector2 mouse)
        {
            LocationVisualObject item = ArtObject;
            if (item == null || dragVertex < 0 || dragVertex >= item.Light.FreeformPoints.Count) return;
            Vector2 source = LightSourceGui(location, frame, item);
            float scale = frame.height / ViewHeight * LocationVisualGeometry.PixelsPerUnit;
            Vector2 local = (mouse - source) / scale;
            item.Light.FreeformPoints[dragVertex] = new Vector2(local.x, -local.y);
            EditorUtility.SetDirty(database);
        }

        private Vector2 LightSourceGui(LocalLocationDefinition location, Rect frame, LocationVisualObject item)
        {
            float scale = frame.height / ViewHeight * LocationVisualGeometry.PixelsPerUnit;
            Vector2 anchor = ToGui(frame, LocationVisualGeometry.ToPixel(location, item.Position));
            return anchor + new Vector2(item.Light.Offset.x, -item.Light.Offset.y) * scale;
        }

        // Сравнение суток: четыре кадра одного места в разные часы.
        private void DrawDayComparison(Rect area)
        {
            float[] hours = { 6, 13, 19, 1 };
            string[] names = { "Утро 06:00", "День 13:00", "Вечер 19:00", "Ночь 01:00" };
            Vector2 half = new Vector2(area.width / 2, area.height / 2);
            for (int i = 0; i < 4; i++)
            {
                Rect cell = new Rect(area.x + (i % 2) * half.x, area.y + (i / 2) * half.y, half.x, half.y);
                Rect frame = AspectFrame(new Rect(cell.x + 4, cell.y + 4, cell.width - 8, cell.height - 8));
                renderer.SetTime(hours[i], (float)EditorApplication.timeSinceStartup);
                preview.camera.GetUniversalAdditionalCameraData().renderPostProcessing = renderer.PostActive;
                renderer.IsolatePost();
                RenderPreviewActors();
                preview.camera.orthographicSize = CanvasSize.y / LocationVisualGeometry.PixelsPerUnit / 2;
                preview.camera.transform.position = new Vector3(0, 0, -10);
                preview.BeginPreview(frame, GUIStyle.none);
                preview.Render(true);
                GUI.DrawTexture(frame, preview.EndPreview(), ScaleMode.StretchToFill);
                GUI.Label(new Rect(frame.x + 6, frame.y + 4, 160, 18), names[i], EditorStyles.whiteBoldLabel);
            }
            renderer.SetTime(hour, (float)EditorApplication.timeSinceStartup);
            LocationWorldRenderer.ClearFrameGlobals();
        }
    }
}
