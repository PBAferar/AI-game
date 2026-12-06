# Роадмапа скриптів Parcel Escape

Огляд коду Unity у папці Assets. У кожній картці є вихідний файл, основна роль, методи, параметри та прямі зв’язки. Список ресурсів показує збережені посилання на скрипт за GUID. Компонент також може потрапити на сцену через екземпляр префаба. Значення в таблицях узяті з оголошень C#; значення конкретного екземпляра дивись у Inspector. [Довідник Inspector](INSPECTOR.md).

## Де почати пошук

| Задача | Що відкрити та перевірити |
|---|---|
| Коробка пропускає свайп або перелітáє смугу | ParcelTumbleController: PointerUp → QueueSide → ShiftLane → StepHop. Перевір режим смуг, висоту підскоку та бокове прискорення. ParcelSquashStretch окремо нахиляє модель. |
| Відліт від стіни | CheckBonk визначає удар, StartBonk запускає відліт. Одна одиниця Bonk Faces дорівнює 90°. |
| Коробка має пробити скло | ParcelBreakableGlass працює тригером із ParcelTumbleController. Для TrackWall перевір тип стіни, поріг маси й наявність ParcelMovement на Rigidbody. |
| Вентилятор не піднімає коробку | ParcelFan перевіряє ціль посадки, затримку й ParcelTumbleController. Далі передає політ у Launch, а лопатям ParcelSpin дає прискорення. |
| Змінилася геометрія або розкладка стін | Почни з TrackPath.Rebuild. TrackCenterline обчислює лінію, TrackFeatureResolver визначає розриви та стіни, TrackMeshBuilder будує геометрію. |
| Потрібен ракурс для перевірки посадки | ParcelOrbitCamera: клавіші 1–6, пробіл для паузи, права кнопка миші для огляду. |

## Довідник за підсистемами

### Навчальний шаблон Unity

#### ReadmeEditor

[ReadmeEditor.cs](<../../Assets/_ToDelete/TutorialInfo/Editor/ReadmeEditor.cs>)

Редактор стартової сторінки. Вибирає Readme й будує Inspector через UI Toolkit. RemoveTutorial є дією очищення шаблону.

**Методи у файлі:** `ReadmeEditor`, `SelectReadmeAutomatically`, `SelectReadme`, `RemoveTutorial`, `OnHeaderGUI`, `OnInspectorGUI`, `CreateInspectorGUI`, `ChainWithClass`.

**Використовує типи проєкту:** Readme.

#### Readme

[Readme.cs](<../../Assets/_ToDelete/TutorialInfo/Readme.cs>)

Дані стартової сторінки шаблону Unity. Section зберігає заголовок, текст та посилання.

**Прямі прив’язки:** [Readme.asset](<../../Assets/_ToDelete/Readme.asset>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `commonStyle` | `StyleSheet` | — |
| `darkStyle` | `StyleSheet` | — |
| `lightStyle` | `StyleSheet` | — |
| `icon` | `Texture2D` | — |
| `title` | `string` | — |
| `sections` | `Section[]` | — |
| `loadedLayout` | `bool` | — |
| `heading, text, linkText, url` | `string` | — |

### Camera

#### ParcelCamera

[ParcelCamera.cs](<../../Assets/ParcelEscape/Gameplay/Camera/Scripts/ParcelCamera.cs>)

Супроводжує ціль у LateUpdate. _target задає об’єкт, _followLag — плавність.

**Методи у файлі:** `Start`, `LateUpdate`.

**Використовує типи проєкту:** IParcelHeading, ParcelMovement, ParcelTumbleController.

**Прямі прив’язки:** [0.unity](<../../Assets/_Recovery/0.unity>), [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>), [Main Camera.prefab](<../../Assets/ParcelEscape/Gameplay/Camera/Prefabs/Main Camera.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_target` | `MonoBehaviour` | — |
| `_followLag` | `float` | 0.18f |

#### ParcelOrbitCamera

[ParcelOrbitCamera.cs](<../../Assets/ParcelEscape/Gameplay/Camera/Scripts/ParcelOrbitCamera.cs>)

Камера огляду. Preset перемикає ракурс, TogglePause керує паузою. _azimuth задає кут, _target — ціль.

**Методи у файлі:** `Start`, `HeadingRotation`, `Preset`, `Update`, `TogglePause`, `OnDisable`, `LateUpdate`, `OnGUI`.

**Використовує типи проєкту:** IParcelHeading, ParcelMovement, ParcelTumbleController.

**Прямі прив’язки:** [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_target` | `MonoBehaviour` | — |
| `_azimuth` | `float` | 55f |
| `_elevation` | `float` | 30f |
| `_distance` | `float` | 7.5f |
| `_lookHeight` | `float` | 0.2f |
| `_followLag` | `float` | 0.12f |
| `_followHeading` | `bool` | true |
| `_ignoreHops` | `bool` | true |
| `_verticalLag` | `float` | 0.25f |
| `_presetBlend` | `float` | 6f |
| `_orbitSpeed` | `float` | 120f |
| `_mouseOrbit` | `float` | 0.25f |
| `_showHelp` | `bool` | true |

### Direction

#### DirectionNode

[DirectionNode.cs](<../../Assets/ParcelEscape/Gameplay/Direction/Scripts/DirectionNode.cs>)

OnTriggerEnter передає напрямок контролеру руху. _showDirectionGizmos та _directionGizmoLength керують підказкою в сцені.

**Методи у файлі:** `OnTriggerEnter`, `OnDrawGizmos`.

**Використовує типи проєкту:** ParcelMovement.

**Прямі прив’язки:** [0.unity](<../../Assets/_Recovery/0.unity>), [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>), [Start Direction.prefab](<../../Assets/ParcelEscape/Gameplay/Direction/Prefabs/Start Direction.prefab>), [Turn Right.prefab](<../../Assets/ParcelEscape/Gameplay/Direction/Prefabs/Turn Right.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_showDirectionGizmos` | `bool` | true |
| `_directionGizmoLength` | `float` | 3f |

### Obstacles

#### ParcelBreakableGlass

[ParcelBreakableGlass.cs](<../../Assets/ParcelEscape/Gameplay/Obstacles/Scripts/ParcelBreakableGlass.cs>)

Break розбиває скло при взаємодії з коробкою. _shardGrid задає поділ на уламки, _shardLifetime — час їх існування.

**Методи у файлі:** `Awake`, `Update`, `OnTriggerEnter`, `Break`.

**Використовує типи проєкту:** ParcelTumbleController.

**Прямі прив’язки:** [Obstacle_WindowWall_C.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_WindowWall_C.prefab>), [Obstacle_WindowWall_L.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_WindowWall_L.prefab>), [Obstacle_WindowWall_R.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_WindowWall_R.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_shardGrid` | `Vector2Int` | new Vector2Int(3, 3) |
| `_shardLifetime` | `float` | 2.5f |
| `_shardMass` | `float` | 0.05f |
| `_respawnAfter` | `float` | 3f |
| `IsBroken` | `bool` | > _broken |

#### ParcelFan

[ParcelFan.cs](<../../Assets/ParcelEscape/Gameplay/Obstacles/Scripts/ParcelFan.cs>)

TryLaunch запускає коробку через контролер руху. _landingTarget задає місце посадки, _apexAboveLanding — висоту над ним.

**Методи у файлі:** `Reset`, `OnTriggerEnter`, `OnTriggerStay`, `TryLaunch`, `OnDrawGizmos`.

**Використовує типи проєкту:** ParcelSpin, ParcelTumbleController.

**Прямі прив’язки:** [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_landingTarget` | `Transform` | — |
| `_apexAboveLanding` | `float` | 1.2f |
| `_faces` | `int` | 0 |
| `_duration` | `float` | 2.6f |
| `_cooldown` | `float` | 1f |

#### ParcelObstacle

[ParcelObstacle.cs](<../../Assets/ParcelEscape/Gameplay/Obstacles/Scripts/ParcelObstacle.cs>)

Kind та SetKind читають і задають _kind. Тип перешкоди використовує контролер коробки.

**Методи у файлі:** `SetKind`.

**Прямі прив’язки:** [Obstacle_LowBarrier.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_LowBarrier.prefab>), [Obstacle_WindowWall_C.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_WindowWall_C.prefab>), [Obstacle_WindowWall_L.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_WindowWall_L.prefab>), [Obstacle_WindowWall_R.prefab](<../../Assets/ParcelEscape/Gameplay/Obstacles/Prefabs/Obstacle_WindowWall_R.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_kind` | `ParcelObstacleKind` | ParcelObstacleKind.Wall |
| `Kind` | `ParcelObstacleKind` | > _kind |

#### ParcelSpin

[ParcelSpin.cs](<../../Assets/ParcelEscape/Gameplay/Obstacles/Scripts/ParcelSpin.cs>)

Update обертає об’єкт, Boost тимчасово прискорює обертання. _degreesPerSecond — швидкість, _boostMultiplier — множник.

**Методи у файлі:** `Boost`, `Update`.

**Прямі прив’язки:** [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_degreesPerSecond` | `float` | 720f |
| `_boostMultiplier` | `float` | 4f |

### Player

#### IParcelHeading

[IParcelHeading.cs](<../../Assets/ParcelEscape/Gameplay/Player/Scripts/IParcelHeading.cs>)

Інтерфейс напрямку для камери. Властивість Forward повертає напрямок руху.

#### ParcelMovement

[ParcelMovement.cs](<../../Assets/ParcelEscape/Gameplay/Player/Scripts/ParcelMovement.cs>)

Імпульсне керування Rigidbody. SetDirection приймає напрямок, FixedUpdate застосовує рух. _forwardImpulseForce і _sideImpulseForce задають поштовхи.

**Методи у файлі:** `Awake`, `SetDirection`, `OnEnable`, `OnDisable`, `OnTouchPressed`, `OnTouchReleased`, `Press`, `Update`, `FixedUpdate`, `PushSide`, `Push`.

**Використовує типи проєкту:** DirectionNode, IParcelHeading.

**Прямі прив’язки:** [0.unity](<../../Assets/_Recovery/0.unity>), [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>), [Player_01.prefab](<../../Assets/ParcelEscape/Gameplay/Player/Prefabs/Player_01.prefab>), [Player_Parcel.prefab](<../../Assets/ParcelEscape/Gameplay/Player/Prefabs/Player_Parcel.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_initialDirectionNode` | `DirectionNode` | — |
| `_forwardImpulseForce` | `float` | 1.3f |
| `_forwardImpulseInterval` | `float` | 0.3f |
| `_forwardImpulseOffset` | `Vector3` | — |
| `_sideImpulseForce` | `float` | 0.8f |
| `_sideImpulseInterval` | `float` | 0.18f |
| `_sideImpulseOffset` | `Vector3` | new Vector3(0.4f, 0.1f, 0.4f) |
| `_enableReleaseBrake` | `bool` | true |
| `_releaseBrakeStrength` | `float` | 0.35f |
| `_initialMass` | `float` | 1f |
| `_minMass` | `float` | 0.1f |
| `_maxMass` | `float` | 20f |
| `_enableAdditionalTorque` | `bool` | — |
| `_forwardTorqueStrength` | `float` | 0.1f |
| `_sideTorqueStrength` | `float` | 0.1f |
| `_torqueRandomness` | `float` | — |
| `_maxSpeed` | `float` | 8f |

#### ParcelSquashStretch

[ParcelSquashStretch.cs](<../../Assets/ParcelEscape/Gameplay/Player/Scripts/ParcelSquashStretch.cs>)

Візуальна деформація й нахил моделі. ApplyLean додає поворот, _controller дає стан руху, _latticeRoot задає корінь деформації.

**Методи у файлі:** `Awake`, `OnEnable`, `OnDisable`, `CollectBones`, `OnImpact`, `OnFlipStarted`, `LateUpdate`, `ApplyLean`, `Apply`, `RestorePose`.

**Використовує типи проєкту:** ParcelTumbleController.

**Прямі прив’язки:** [Player_Parcel.prefab](<../../Assets/ParcelEscape/Gameplay/Player/Prefabs/Player_Parcel.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_controller` | `ParcelTumbleController` | — |
| `_latticeRoot` | `Transform` | — |
| `_impactSquash` | `float` | 1.3f |
| `_pushStretch` | `float` | 1.2f |
| `_squashStiffness` | `float` | 260f |
| `_squashDamping` | `float` | 9f |
| `_maxSquash` | `float` | 0.35f |
| `_maxStretch` | `float` | 0.3f |
| `_liftStretch` | `float` | 0.15f |
| `_liftCrouch` | `float` | 0.25f |
| `_bulge` | `float` | 0.9f |
| `_lagFromSpin` | `float` | 0.035f |
| `_lagFromSideSpeed` | `float` | 0.03f |
| `_lagStiffness` | `float` | 170f |
| `_lagDamping` | `float` | 6f |
| `_maxLag` | `float` | 0.3f |
| `_yawToFlight` | `float` | 0.6f |
| `_maxYaw` | `float` | 30f |
| `_rollPerSpeed` | `float` | 4f |
| `_maxRoll` | `float` | 18f |
| `_leanStiffness` | `float` | 140f |
| `_leanDamping` | `float` | 24f |
| `_visual` | `Transform` | — |
| `_enabledInEditMode` | `bool` | — |
| `Squash` | `float` | > _squash |

#### ParcelTumbleController

[ParcelTumbleController.cs](<../../Assets/ParcelEscape/Gameplay/Player/Scripts/ParcelTumbleController.cs>)

Керує фізикою коробки. QueueSide та ShiftLane задають смугу, StepHop веде політ, StartBonk запускає відліт, Respawn повертає гравця. _track задає трасу, _laneCount — кількість смуг, _bonkFaces — оберт у чвертях оберту.

**Методи у файлі:** `Awake`, `Update`, `PointerDown`, `PointerHeld`, `PointerUp`, `QueueSide`, `FixedUpdate`, `SampleTrack`, `PickTrack`, `ClampLane`, `ShiftLane`, `StepRest`, `TryStartNextFlip`, `StartFlip`, `StepFlip`, `FlipAngle`, `Touchdown`, `Land`, `StartHop`, `Launch`, `Smooth`, `LiftFlightT`, `LiftWarp`, `LiftBezier`, `Sq`, `LiftPoint`, `LiftRotation`, `AngularVelocityBetween`, `StepLift`, `RequestJump`, `DoJump`, `FindJumpObstacle`, `StartBonk`, `StepHop`, `StepAir`, `ApplyWall`, `CheckDeath`, `Respawn`, `Settle`, `NearestFaceRotation`, `SnapToFace`, `SettleTo`, `NearestAxis`, `ExtentAlong`, `IsPathBlocked`, `IsBlocked`, `CheckBonk`, `OnCollisionEnter`, `OnCollisionStay`, `Collect`, `OnDrawGizmos`.

**Використовує типи проєкту:** ParcelObstacle, IParcelHeading, ParcelSquashStretch, TrackPath, TrackWall.

**Прямі прив’язки:** [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>), [Player_Parcel.prefab](<../../Assets/ParcelEscape/Gameplay/Player/Prefabs/Player_Parcel.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_track` | `TrackPath` | — |
| `_fallbackForward` | `Vector3` | Vector3.forward |
| `_autoSwitchTracks` | `bool` | true |
| `_autoForward` | `bool` | true |
| `_flipDuration` | `float` | 0.18f |
| `_restTime` | `float` | 0.03f |
| `_brakeAngle` | `float` | 70f |
| `_landingSpeed` | `float` | 0.45f |
| `_flipGrip` | `float` | 0.85f |
| `_stopAtObstacles` | `bool` | true |
| `_hopHeight` | `float` | 0.45f |
| `_facesPerPush` | `int` | 2 |
| `_hopSpinGrip` | `float` | 0.5f |
| `_jumpHeight` | `float` | 1.5f |
| `_jumpLength` | `float` | 4f |
| `_jumpFaces` | `int` | 4 |
| `_jumpBuffer` | `float` | 0.9f |
| `_jumpTakeoffGrace` | `float` | 0.1f |
| `_jumpAssist` | `bool` | true |
| `_jumpAssistRange` | `float` | 7f |
| `_jumpAssistMaxLength` | `float` | 7f |
| `_bonkEnabled` | `bool` | true |
| `_bonkHeight` | `float` | 0.6f |
| `_bonkFaces` | `int` | 2 |
| `_bonkDistance` | `float` | 1.1f |
| `_bonkOnlyTrackWalls` | `bool` | true |
| `_useLanes` | `bool` | true |
| `_laneWidthOverride` | `float` | 0f |
| `_laneCount` | `int` | 3 |
| `_maxLateralSpeed` | `float` | 12f |
| `_minSteerTime` | `float` | 0.06f |
| `_lateralAcceleration` | `float` | 45f |
| `_spinFollowsFlight` | `bool` | false |
| `_sideFlipDuration` | `float` | 0.15f |
| `_inputBuffer` | `float` | 0.4f |
| `_settleStrength` | `float` | 10f |
| `_settledAngle` | `float` | 8f |
| `_restSlideDamping` | `float` | 0.3f |
| `_stuckTime` | `float` | 0.35f |
| `_fallGravityMultiplier` | `float` | 1.8f |
| `_airSpinDamping` | `float` | 3f |
| `_airDelay` | `float` | 0.12f |
| `_wallBounce` | `float` | 0f |
| `_killDepth` | `float` | 10f |
| `_swipeScreenFraction` | `float` | 0.06f |
| `_tapMaxTime` | `float` | 0.25f |
| `_holdToRepeat` | `bool` | true |
| `_holdDelay` | `float` | 0.3f |
| `_drawDebug` | `bool` | true |
| `State` | `TumbleState` | > _state |
| `Grounded` | `bool` | > _grounded |
| `GroundNormal` | `Vector3` | > _groundNormal |
| `TargetLane` | `int` | > _targetLane |
| `LaneWidth` | `float` | > _laneWidthOverride > 0f ? _laneWidthOverride : (_track ? _track.LaneWidth : 2.33f) |
| `Lateral` | `float` | > _lateral |
| `IsJumping` | `bool` | > _isJump && _state == TumbleState.Hop |
| `IsLaunching` | `bool` | > _isLaunch && _state == TumbleState.Hop |
| `LiftProgress` | `float` | > IsLaunching ? Mathf.Clamp01((Time.time - _hopStart) / Mathf.Max(0.01f, _liftDuration)) : 0f |
| `LiftAnticipating` | `bool` | > IsLaunching && Time.time - _hopStart < _liftAnticipation |
| `CurrentTrack` | `TrackPath` | > _track |
| `_liftAnticipation` | `float` | 0.18f |
| `_liftHang` | `float` | 0.55f |
| `_liftCurlBack` | `float` | 0.6f |
| `_liftArcExtra` | `float` | 0.3f |
| `_liftFlip` | `float` | 90f |
| `_liftTwirl` | `float` | 180f |
| `_liftWobble` | `float` | 8f |
| `_liftSway` | `float` | 0.15f |

### Track

#### TrackPathEditor

[TrackPathEditor.cs](<../../Assets/ParcelEscape/Gameplay/Track/Editor/TrackPathEditor.cs>)

Інструмент редактора для TrackPath. Керує редагуванням траси у Scene View. s_pointColor і s_selectedColor задають кольори точок.

**Методи у файлі:** `OnEnable`, `OnDisable`, `OnInspectorGUI`, `DrawSelectedPoint`, `DrawButtons`, `DrawZoneButtons`, `AddZone`, `DrawStats`, `OnSceneGUI`, `DrawCenterline`, `DrawPoints`, `DrawSlopeHandle`, `DrawCorners`, `DrawZones`, `DrawZoneBand`, `DrawManualRows`, `DragStation`, `DrawMetricsPanel`, `MetricSlider`, `DrawMetrics`, `DragAlong`, `SetMetric`, `Snap`, `DrawWireBox`, `HandleAddPoint`, `HandleDelete`, `DeleteSelected`, `OnUndoRedo`, `Apply`.

**Використовує типи проєкту:** TrackFeature, TrackFeatureResolver, TrackPath, TrackPoint, TrackProfile.

#### TrackCenterline

[TrackCenterline.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackCenterline.cs>)

Build розраховує центральну лінію траси для TrackPath. Position та Forward у вибірці описують точку й напрямок.

**Методи у файлі:** `Build`, `ComputeCorner`, `BuildPlan`, `AddLine`, `AddArc`, `EvaluatePlan`, `TotalStation`, `BuildProfile`, `BuildSmoothTangents`, `EndTangent`, `EvaluateHeight`, `EvaluateSmoothHeight`, `FindSegment`, `CollectStations`, `LiftCornersToProfile`, `Flat`.

**Використовує типи проєкту:** TrackPoint.

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `Position` | `Vector3` | — |
| `Forward` | `Vector3` | — |
| `Right` | `Vector3` | — |
| `Tangent` | `Vector3` | — |
| `Up` | `Vector3` | — |
| `Distance` | `float` | — |
| `Station` | `float` | — |
| `Grade` | `float` | — |
| `IsValid` | `bool` | — |
| `Center` | `Vector3` | — |
| `ArcStart` | `Vector3` | — |
| `ArcEnd` | `Vector3` | — |
| `Radius` | `float` | — |
| `RequestedRadius` | `float` | — |
| `AngleDegrees` | `float` | — |
| `TurnsRight` | `bool` | — |
| `IsClamped` | `bool` | — |
| `IsValid` | `bool` | — |
| `StartStation` | `float` | — |
| `EndStation` | `float` | — |
| `StartHeight` | `float` | — |
| `GradeIn` | `float` | — |
| `GradeOut` | `float` | — |
| `Length` | `float` | — |
| `RequestedLength` | `float` | — |
| `IsClamped` | `bool` | — |
| `IsArc` | `bool` | — |
| `Start` | `Vector3` | — |
| `Direction` | `Vector3` | — |
| `Center` | `Vector3` | — |
| `StartOffset` | `Vector3` | — |
| `SignedAngle` | `float` | — |
| `StartStation` | `float` | — |
| `Length` | `float` | — |

#### TrackFeature

[TrackFeature.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackFeature.cs>)

Дані елементів траси. Rows зберігає ряди стін, GetLane повертає тип стіни на смузі. Дані читає TrackFeatureResolver.

**Методи у файлі:** `GetLane`.

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `Offset` | `float` | — |
| `Left` | `TrackWallType` | TrackWallType.None |
| `Center` | `TrackWallType` | TrackWallType.Glass |
| `Right` | `TrackWallType` | TrackWallType.None |
| `Name` | `string` | "Zone" |
| `Type` | `TrackFeatureType` | TrackFeatureType.Gap |
| `Mode` | `TrackFeatureMode` | TrackFeatureMode.Auto |
| `StartStation` | `float` | — |
| `EndStation` | `float` | 20f |
| `Seed` | `int` | 1 |
| `GapMinLength` | `float` | 2f |
| `GapMaxLength` | `float` | 4f |
| `GapMaxCount` | `int` | 2 |
| `GapMinSpacing` | `float` | 8f |
| `RowSpacingMin` | `float` | 6f |
| `RowSpacingMax` | `float` | 10f |
| `FullRowChance` | `float` | 0.3f |
| `MetalWeight` | `float` | 1f |
| `GlassWeight` | `float` | 1f |
| `WoodWeight` | `float` | 1f |
| `Rows` | `List<TrackWallRow>` | new List<TrackWallRow>() |
| `Length` | `float` | > Mathf.Max(0f, EndStation - StartStation) |

#### TrackFeatureResolver

[TrackFeatureResolver.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackFeatureResolver.cs>)

Resolve перетворює елементи траси на розриви та місця стін. Station і Lane визначають позицію стіни.

**Методи у файлі:** `Resolve`, `ResolveGaps`, `ResolveWalls`, `BuildAutoRow`, `PickType`, `AddWall`, `IsNearGap`, `MergeGaps`, `Lerp`.

**Використовує типи проєкту:** TrackFeature.

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `Station` | `float` | — |
| `Lane` | `int` | — |
| `Type` | `TrackWallType` | — |

#### TrackGeneratedContent

[TrackGeneratedContent.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackGeneratedContent.cs>)

Позначає контейнер згенерованих об’єктів TrackPath. LayoutHash читає та оновлює _layoutHash для перевірки змін розкладки.

**Прямі прив’язки:** [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_layoutHash` | `int` | — |

#### TrackMeshBuilder

[TrackMeshBuilder.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackMeshBuilder.cs>)

Build збирає геометрію за вибірками траси, профілем і розривами. Vertices і Triangles містять дані меша, CollisionVertices — вершини колізії.

**Методи у файлі:** `Clear`, `Build`, `FindSolidRuns`, `IsInGap`, `BuildStrips`, `AddBorderStrips`, `ComputeStripDistances`, `AddStrip`, `AddQuad`, `AddCaps`, `AddCapPolygon`, `ToWorld`.

**Використовує типи проєкту:** TrackProfile.

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `A` | `Vector2` | — |
| `B` | `Vector2` | — |
| `Normal` | `Vector2` | — |
| `Submesh` | `int` | — |
| `UStart` | `float` | — |
| `UEnd` | `float` | — |
| `VScale` | `float` | — |
| `VLateral` | `float` | — |
| `IsCollision` | `bool` | — |

#### TrackPath

[TrackPath.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackPath.cs>)

Об’єднує точки, профіль і генерацію траси. FindNearestStation знаходить позицію вздовж траси для руху гравця. _points — опорні точки, _defaultCornerRadius — типовий радіус.

**Методи у файлі:** `SetPoint`, `AddPointAtEnd`, `AddPoint`, `InsertPoint`, `InsertPointAfter`, `RemovePoint`, `Evaluate`, `FindNearestStation`, `Rebuild`, `BuildCenterline`, `NewPoint`, `Reset`, `OnEnable`, `OnDestroy`, `OnValidate`, `SyncGeneratedWalls`, `ComputeLayoutHash`, `StablePrefabHash`, `GetWallPrefab`, `FindSampleAbove`, `EnsureMeshes`, `UpdateCollider`, `DestroyMesh`.

**Використовує типи проєкту:** TrackCenterline, TrackFeature, TrackFeatureResolver, TrackGeneratedContent, TrackMeshBuilder, TrackPoint, TrackProfile, TrackWall.

**Прямі прив’язки:** [ControlPrototype.unity](<../../Assets/ParcelEscape/Scenes/ControlPrototype.unity>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_points` | `List<TrackPoint>` | new List<TrackPoint>() |
| `_defaultCornerRadius` | `float` | 5f |
| `_slopeMode` | `TrackSlopeMode` | TrackSlopeMode.Smooth |
| `_defaultSlopeSmoothing` | `float` | 12f |
| `_profile` | `TrackProfile` | new TrackProfile() |
| `_features` | `List<TrackFeature>` | new List<TrackFeature>() |
| `_metalWallPrefab` | `TrackWall` | — |
| `_glassWallPrefab` | `TrackWall` | — |
| `_woodWallPrefab` | `TrackWall` | — |
| `_wallHeight` | `float` | 2f |
| `_parcelReferenceSize` | `float` | 0.8f |
| `_arcAngleStep` | `float` | 5f |
| `_maxStraightSegmentLength` | `float` | 4f |
| `_slopeSampleStep` | `float` | 0.75f |
| `_floorMaterial` | `Material` | — |
| `_borderMaterial` | `Material` | — |
| `_deckMaterial` | `Material` | — |
| `_generateCollider` | `bool` | true |
| `_colliderMaterial` | `PhysicsMaterial` | — |
| `Points` | `IReadOnlyList<TrackPoint>` | > _points |
| `Samples` | `IReadOnlyList<TrackSample>` | > _samples |
| `Corners` | `IReadOnlyList<TrackCorner>` | > _corners |
| `Slopes` | `IReadOnlyList<TrackSlopeCurve>` | > _slopes |
| `Gaps` | `IReadOnlyList<Vector2>` | > _gaps |
| `WallPlacements` | `IReadOnlyList<TrackWallPlacement>` | > _wallPlacements |
| `Features` | `List<TrackFeature>` | > _features |
| `DefaultSlopeSmoothing` | `float` | > _defaultSlopeSmoothing |
| `SlopeMode` | `TrackSlopeMode` | > _slopeMode |
| `Profile` | `TrackProfile` | > _profile |
| `DefaultCornerRadius` | `float` | > _defaultCornerRadius |
| `MinCornerRadius` | `float` | > _profile.HalfOuterWidth + MinRadiusMargin |
| `Length` | `float` | > _samples.Count > 0 ? _samples[_samples.Count - 1].Distance : 0f |
| `TotalStation` | `float` | > _samples.Count > 0 ? _samples[_samples.Count - 1].Station : 0f |
| `LaneWidth` | `float` | > _profile.FloorWidth / TrackFeatureResolver.LaneCount |
| `WallHeight` | `float` | > _wallHeight |
| `ParcelReferenceSize` | `float` | > _parcelReferenceSize |

#### TrackPoint

[TrackPoint.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackPoint.cs>)

Дані однієї опорної точки TrackPath. Конструктор приймає позицію та параметри згладження. Position і CornerRadius задають місце й радіус повороту.

**Методи у файлі:** `TrackPoint`.

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `Position` | `Vector3` | — |
| `CornerRadius` | `float` | — |
| `SlopeSmoothing` | `float` | — |

#### TrackProfile

[TrackProfile.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackProfile.cs>)

Описує поперечний профіль для побудови меша. _floorWidth і _floorThickness задають ширину й товщину полотна, BorderChamfer обмежує фаску борта.

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_floorWidth` | `float` | 4f |
| `_floorThickness` | `float` | 0.3f |
| `_borderWidth` | `float` | 0.2f |
| `_borderHeight` | `float` | 0.6f |
| `_borderChamfer` | `float` | 0.03f |
| `_floorTileLength` | `float` | 4f |
| `_fitFloorUVToWidth` | `bool` | — |
| `_borderTileLength` | `float` | 1f |
| `_fitBorderUVToProfile` | `bool` | — |
| `_deckTileLength` | `float` | 2f |
| `FloorWidth` | `float` | > _floorWidth |
| `FloorThickness` | `float` | > _floorThickness |
| `BorderWidth` | `float` | > _borderWidth |
| `BorderHeight` | `float` | > _borderHeight |
| `FloorTileLength` | `float` | > _floorTileLength |
| `FitFloorUVToWidth` | `bool` | > _fitFloorUVToWidth |
| `BorderTileLength` | `float` | > _borderTileLength |
| `FitBorderUVToProfile` | `bool` | > _fitBorderUVToProfile |
| `DeckTileLength` | `float` | > _deckTileLength |
| `HalfFloorWidth` | `float` | > _floorWidth * 0.5f |
| `HalfOuterWidth` | `float` | > HalfFloorWidth + _borderWidth |
| `HasBorders` | `bool` | > _borderWidth > 0.001f && _borderHeight > 0.001f |
| `BorderChamfer` | `float` | > Mathf.Min(_borderChamfer, _borderWidth * 0.5f, _borderHeight) |

#### TrackWall

[TrackWall.cs](<../../Assets/ParcelEscape/Gameplay/Track/Scripts/TrackWall.cs>)

OnCollisionEnter обробляє удар, Break і SpawnShards відповідають за руйнування. _type задає тип стіни, _width — ширину.

**Методи у файлі:** `OnCollisionEnter`, `Break`, `SpawnShards`, `FindShardMaterial`.

**Використовує типи проєкту:** ParcelMovement.

**Прямі прив’язки:** [Wall_Glass.prefab](<../../Assets/ParcelEscape/Gameplay/Track/Prefabs/Wall_Glass.prefab>), [Wall_Metal.prefab](<../../Assets/ParcelEscape/Gameplay/Track/Prefabs/Wall_Metal.prefab>), [Wall_Wood.prefab](<../../Assets/ParcelEscape/Gameplay/Track/Prefabs/Wall_Wood.prefab>).

| Поле компонента або структури даних | Тип | Початкове значення в коді |
|---|---|---|
| `_type` | `TrackWallType` | TrackWallType.Glass |
| `_width` | `float` | 4f / 3f |
| `_height` | `float` | 2f |
| `_breakable` | `bool` | true |
| `_breakablePart` | `Transform` | — |
| `_breakMinMass` | `float` | — |
| `_shardGrid` | `Vector2Int` | new Vector2Int(3, 4) |
| `_shardLifetime` | `float` | 2.5f |
| `_shardMass` | `float` | 0.05f |
| `_keepSpeed` | `float` | 0.8f |
| `Type` | `TrackWallType` | > _type |
| `Width` | `float` | > _width |
| `Height` | `float` | > _height |
| `IsBreakable` | `bool` | > _breakable && _type != TrackWallType.Metal && _type != TrackWallType.None |
| `BreakMinMass` | `float` | > _breakMinMass |

### Інструменти редактора

#### ParcelRemoteInput

[ParcelRemoteInput.cs](<../../Assets/ParcelEscape/Tools/Editor/ParcelRemoteInput.cs>)

Інструмент редактора. Connect підключає віддалений ввід для тестування.

**Методи у файлі:** `ParcelRemoteInput`, `Connect`.

#### SaveAllShortcut

[SaveAllShortcut.cs](<../../Assets/ParcelEscape/Tools/Editor/SaveAllShortcut.cs>)

Шорткат редактора. SaveAll запускає збереження.

**Методи у файлі:** `SaveAll`.
