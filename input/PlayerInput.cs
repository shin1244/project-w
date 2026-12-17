using Godot;
using System;
using System.Collections.Generic;

public partial class PlayerInput : Node
{
	[Export] public Camera3D Camera;
	[Export(PropertyHint.Layers3DPhysics)] public uint SelectionMask = 1u << 1;
	[Export(PropertyHint.Layers3DPhysics)] public uint ResourceMask = 1u << 2;
	[Export(PropertyHint.Layers3DPhysics)] public uint BuildingMask = 1u << 3;
	[Export(PropertyHint.Layers3DPhysics)] public uint ObjectiveMask = TributeEventView.PickLayer;
	[Export] public SelectionBox SelectionBox;
	[Export] public BuildingPlacement Placement;
	[Export] public CommandPanel Commands;
	// 지휘관의 미니언 배치 패널(TAB). Main이 넣어 줍니다.
	public MinionPanel Minions { get; set; }
	[Export] public HeroSkillPanel Skills;

	public event Action<Unit> UnitClicked;
	public event Action<Unit, bool, bool> ModifiedUnitSelectionRequested;
	public event Action<Rect2> ModifiedBoxSelectionRequested;
	public event Action<int, bool, bool> ControlGroupRequested;
	public event Action CameraHomeRequested;
	public event Action<Building> BuildingClicked;
	public event Action<ResourceNode> ResourceClicked;
	public event Action SelectionCleared;
	// target: Unit / Building / ResourceNode / TributeEventView / null(땅).
	public event Action<Node3D, Vector3> ContextClicked;
	public event Action<Node3D> AttackTargetClicked;
	public event Action<Vector3> AttackGroundClicked;
	public event Action StopRequested;
	public event Action HoldRequested;
	public event Action<SkillInput> SkillRequested;
	public event Action<int?> SkillTargetingChanged;
	public event Action<bool> AttackTargetingChanged;
	// Team signals: Alt+click sends one chosen from what is under the cursor (kind null);
	// holding G, a left press opens a wheel and the release picks its direction (docs/signals.md).
	public event Action<Node3D, Vector3, TeamSignalKind?> SignalRequested;
	public event Action<Vector2?, TeamSignalKind?> SignalWheelChanged;
	public bool IsSignalWheelOpen => _signalWheel.HasValue;
	private Vector2? _signalWheel;
	private TeamSignalKind? _signalChoice;
	public bool IsAttackTargeting { get; private set; }
	public bool Spectating { get; set; }
	public bool IsSkillTargeting => _skillSlot.HasValue;
	private int? _skillSlot;
	private int _skillGeneration;

	private const float RayLength = 1000f;
	private static readonly Plane GroundPlane = new(Vector3.Up, 0);

	private bool _leftPressed;
	private bool _dragging;
	private Vector2 _dragStart;
	private bool _shiftSelection, _doubleClick;
	private int _lastGroup;
	private ulong _lastGroupTime;

	private const float DragThreshold = 6f;

	public event Action<Rect2> BoxSelectionRequested;

	// 광선 조회는 물리 프레임에서 실행하고, 박스 선택과 이동도 같은 순서를 지킵니다.
	private readonly Queue<Action> _actions = new();

	public override void _Ready()
	{
		GetWindow().FocusExited += CancelInput;
		if (GodotObject.IsInstanceValid(Skills))
		{
			Skills.TargetingRequested += BeginSkillTargeting;
			Skills.AvailabilityChanged += OnSkillAvailabilityChanged;
		}
		if (GodotObject.IsInstanceValid(Commands))
		{
			Commands.BuildMenuOpened += OnBuildMenuOpened;
			Commands.AttackRequested += BeginAttackTargeting;
			Commands.StopRequested += QueueStop;
			Commands.HoldRequested += QueueHold;
			Commands.SiegeRequested += CancelTargeting;
		}
	}

	private void BeginAttackTargeting()
	{
		if (Spectating) return;
		if (!GodotObject.IsInstanceValid(Camera)) return;
		SetSkillTargeting(null);
		Placement?.Cancel();
		CancelDrag();
		_lastGroup = 0;
		SetAttackTargeting(true);
	}

	private void BeginSkillTargeting(int slot)
	{
		if (Skills?.CanUse(slot) != true || !GodotObject.IsInstanceValid(Camera)) return;
		Placement?.Cancel();
		Commands?.CancelMenu();
		CancelDrag();
		SetAttackTargeting(false);
		_lastGroup = 0;
		if (Skills.Definition(slot)?.Target == SkillTargetMode.Self)
		{
			SetSkillTargeting(null);
			SkillRequested?.Invoke(new SkillInput(slot));
		}
		else SetSkillTargeting(slot);
	}

	private void OnSkillAvailabilityChanged()
	{
		if (_skillSlot is int slot && Skills?.CanUse(slot) != true) SetSkillTargeting(null);
	}

	private void QueueStop()
	{
		CancelTargeting();
		CancelDrag();
		_actions.Enqueue(() => StopRequested?.Invoke());
	}

	private void QueueHold()
	{
		CancelTargeting();
		CancelDrag();
		_actions.Enqueue(() => HoldRequested?.Invoke());
	}

	private void OnBuildMenuOpened()
	{
		Placement?.Cancel();
		CancelDrag();
		SetAttackTargeting(false);
		SetSkillTargeting(null);
		_lastGroup = 0;
	}

	// UI 위에서 버튼을 떼어도, 게임 화면에서 시작한 드래그를 끝냅니다.
	public override void _Input(InputEvent @event)
	{
		Commands?.ObserveKeyRelease(@event);
		if (Placement is { Active: true } &&
			(@event is InputEventKey { Pressed: true, Keycode: Key.Escape } ||
			 @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }))
		{
			Placement.Cancel();
			GetViewport().SetInputAsHandled();
			return;
		}
		// TAB: 지휘관의 미니언 배치 패널을 열고 닫습니다. 글을 입력하는 중에는 건드리지 않습니다.
		if (@event is InputEventKey { Pressed: true } tabKey &&
			(tabKey.PhysicalKeycode == Key.Tab || tabKey.Keycode == Key.Tab) &&
			GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit) &&
			Minions?.TryToggleView(tabKey) == true)
		{
			GetViewport().SetInputAsHandled();
			return;
		}
		if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape } &&
			Commands?.TryHandleShortcut(@event) == true)
		{
			GetViewport().SetInputAsHandled();
			return;
		}
		if ((IsAttackTargeting || IsSkillTargeting) && @event is InputEventKey { Pressed: true, Keycode: Key.Escape })
		{
			SetAttackTargeting(false);
			SetSkillTargeting(null);
			GetViewport().SetInputAsHandled();
			return;
		}
		if (_signalWheel.HasValue)
		{
			HandleSignalWheelEvent(@event);
			return;
		}
		if (_leftPressed)
			HandleDragEvent(@event);
	}

	private void HandleSignalWheelEvent(InputEvent @event)
	{
		Vector2 center = _signalWheel.Value;
		if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape } ||
			@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
			CloseSignalWheel();
		else if (@event is InputEventMouseMotion motion)
		{
			_signalChoice = TeamSignals.WheelChoice(motion.Position - center);
			SignalWheelChanged?.Invoke(center, _signalChoice);
		}
		else if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release)
		{
			TeamSignalKind? choice = TeamSignals.WheelChoice(release.Position - center);
			CloseSignalWheel();
			QueueSignal(center, choice);
		}
		else return;
		GetViewport().SetInputAsHandled();
	}

	private void CloseSignalWheel()
	{
		if (!_signalWheel.HasValue) return;
		_signalWheel = null;
		_signalChoice = null;
		SignalWheelChanged?.Invoke(null, null);
	}

	private void QueueSignal(Vector2 position, TeamSignalKind? kind)
	{
		Vector3 origin = Camera.ProjectRayOrigin(position);
		Vector3 direction = Camera.ProjectRayNormal(position);
		_actions.Enqueue(() =>
		{
			if (GroundPlane.IntersectsRay(origin, direction) is not Vector3 point) return;
			Node3D target = FindTarget(origin, direction, SelectionMask | BuildingMask | ObjectiveMask);
			SignalRequested?.Invoke(target, point, kind);
		});
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventKey { Pressed: true } homeKey &&
			(homeKey.PhysicalKeycode == Key.Space || homeKey.Keycode == Key.Space))
		{
			if (!homeKey.Echo && !_leftPressed && !homeKey.CtrlPressed && !homeKey.AltPressed && !homeKey.MetaPressed)
				_actions.Enqueue(() => CameraHomeRequested?.Invoke());
			GetViewport().SetInputAsHandled();
			return;
		}
		if (!_leftPressed && Skills?.TryHandleShortcut(@event) == true)
		{
			GetViewport().SetInputAsHandled();
			return;
		}
		if (!_leftPressed && Commands?.TryHandleShortcut(@event) == true)
		{
			_lastGroup = 0;
			if (Commands.IsBuildMenuOpen) Placement?.Cancel();
			GetViewport().SetInputAsHandled();
			return;
		}
		if (@event is InputEventKey groupKey && groupKey.Pressed && TryGroupNumber(groupKey, out int number))
		{
			if (!groupKey.Echo && !_leftPressed && !groupKey.AltPressed && !groupKey.MetaPressed && !groupKey.ShiftPressed)
			{
				bool save = groupKey.CtrlPressed;
				ulong now = Time.GetTicksMsec();
				bool focus = !save && _lastGroup == number && now - _lastGroupTime <= 350;
				_lastGroup = save || focus ? 0 : number;
				_lastGroupTime = now;
				Placement?.Cancel();
				Commands?.CancelMenu();
				SetAttackTargeting(false);
				SetSkillTargeting(null);
				_actions.Enqueue(() => ControlGroupRequested?.Invoke(number, save, focus));
			}
			GetViewport().SetInputAsHandled();
			return;
		}
		if (@event is InputEventKey key && key.Pressed &&
			(key.PhysicalKeycode == Key.A || key.Keycode == Key.A))
		{
			_lastGroup = 0;
			if (!key.Echo && !_leftPressed && GodotObject.IsInstanceValid(Camera))
			{
				BeginAttackTargeting();
			}
			GetViewport().SetInputAsHandled();
			return;
		}

		if (Placement is { Active: true } && @event is InputEventMouseButton placementClick &&
			placementClick.ButtonIndex is MouseButton.Left or MouseButton.Right)
		{
			if (placementClick.Pressed)
			{
				if (placementClick.ButtonIndex == MouseButton.Right) Placement.Cancel();
				else if (Placement.PlacingZone) Placement.StartZoneStroke(placementClick.Position);
				else Placement.TryPlace(placementClick.Position);
			}
			// A zone is a press-drag-release stroke: releasing sends it.
			else if (placementClick.ButtonIndex == MouseButton.Left && Placement.PlacingZone)
				Placement.TryPlace(placementClick.Position);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_leftPressed)
		{
			HandleDragEvent(@event);
			return;
		}

		if (@event is not InputEventMouseButton mouse || !mouse.Pressed)
			return;

		if (mouse.ButtonIndex != MouseButton.Left && mouse.ButtonIndex != MouseButton.Right)
			return;

		if (!GodotObject.IsInstanceValid(Camera))
			return;
		_lastGroup = 0;

		if (mouse.ButtonIndex == MouseButton.Left && !Spectating && !IsSkillTargeting && !IsAttackTargeting &&
			(mouse.AltPressed || Input.IsPhysicalKeyPressed(Key.G)))
		{
			if (mouse.AltPressed) QueueSignal(mouse.Position, null);
			else
			{
				_signalWheel = mouse.Position;
				_signalChoice = null;
				SignalWheelChanged?.Invoke(mouse.Position, null);
			}
		}
		else if (mouse.ButtonIndex == MouseButton.Left)
		{
			if (IsSkillTargeting)
			{
				QueueSkillTarget(mouse.Position);
			}
			else if (IsAttackTargeting)
			{
				// 공격 클릭은 선택을 바꾸지 않으며, 한 번 클릭하면 모드가 종료됩니다.
				QueueAttack(mouse.Position);
				SetAttackTargeting(false);
			}
			else
			{
				_leftPressed = true;
				_dragging = false;
				_dragStart = mouse.Position;
				_shiftSelection = mouse.ShiftPressed;
				_doubleClick = mouse.DoubleClick;
			}
		}
		else
		{
			if (IsSkillTargeting)
			{
				SetSkillTargeting(null);
				GetViewport().SetInputAsHandled();
				return;
			}
			SetAttackTargeting(false);
			QueueClick(mouse.ButtonIndex, mouse.Position);
		}
		GetViewport().SetInputAsHandled();
	}

	private void HandleDragEvent(InputEvent @event)
	{
		if (!GodotObject.IsInstanceValid(Camera))
		{
			CancelDrag();
			return;
		}

		if (@event is InputEventKey key && key.Pressed && key.Keycode == Key.Escape ||
			@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
		{
			CancelDrag();
			GetViewport().SetInputAsHandled();
		}
		else if (@event is InputEventMouseMotion motion)
		{
			UpdateDrag(motion.Position);
			GetViewport().SetInputAsHandled();
		}
		else if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } mouse)
		{
			UpdateDrag(mouse.Position);
			if (_dragging)
			{
				Rect2 rect = new Rect2(_dragStart, mouse.Position - _dragStart).Abs();
				bool shift = _shiftSelection;
				_actions.Enqueue(() =>
				{
					if (shift) ModifiedBoxSelectionRequested?.Invoke(rect);
					else BoxSelectionRequested?.Invoke(rect);
				});
			}
			else
				QueueClick(MouseButton.Left, mouse.Position, _shiftSelection, _doubleClick);

			CancelDrag();
			GetViewport().SetInputAsHandled();
		}
	}

	private void UpdateDrag(Vector2 position)
	{
		_dragging |= _dragStart.DistanceSquaredTo(position) >= DragThreshold * DragThreshold;
		if (_dragging)
			SelectionBox?.ShowRect(new Rect2(_dragStart, position - _dragStart).Abs());
	}

	private void CancelDrag()
	{
		_leftPressed = false;
		_dragging = false;
		SelectionBox?.Hide();
	}

	private void SetAttackTargeting(bool active)
	{
		if (IsAttackTargeting == active)
			return;
		IsAttackTargeting = active;
		UpdateTargetCursor();
		AttackTargetingChanged?.Invoke(active);
	}

	private void SetSkillTargeting(int? slot)
	{
		_skillSlot = slot;
		_skillGeneration++;
		Skills?.SetTargeting(slot);
		UpdateTargetCursor();
		SkillTargetingChanged?.Invoke(slot);
	}

	private void UpdateTargetCursor() => Input.SetDefaultCursorShape(
		IsAttackTargeting || IsSkillTargeting ? Input.CursorShape.Cross : Input.CursorShape.Arrow);

	private void CancelInput()
	{
		Placement?.Cancel();
		Commands?.CancelMenu();
		CancelDrag();
		CloseSignalWheel();
		SetAttackTargeting(false);
		SetSkillTargeting(null);
		_lastGroup = 0;
		_actions.Clear();
	}

	public void ResetInteraction() => CancelInput();

	public void CancelTargeting()
	{
		Placement?.Cancel();
		Commands?.CancelMenu();
		SetAttackTargeting(false);
		SetSkillTargeting(null);
		_lastGroup = 0;
	}

	public void QueueMinimapMove(Vector3 point)
	{
		CancelTargeting();
		_actions.Enqueue(() => ContextClicked?.Invoke(null, point));
	}

	// A 다음 미니맵 왼쪽 클릭: 카메라는 그대로 두고 그 지점으로 공격 이동합니다.
	public void QueueMinimapAttack(Vector3 point)
	{
		if (!IsAttackTargeting) return;
		SetAttackTargeting(false);
		_actions.Enqueue(() => AttackGroundClicked?.Invoke(point));
	}

	// 부대 번호: 숫자 줄 1~9와 넘패드 1~9가 같습니다(넘패드는 Num Lock과 상관없이 물리 키로 봅니다).
	private static bool TryGroupNumber(InputEventKey key, out int number)
	{
		Key code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
		number = code is >= Key.Kp1 and <= Key.Kp9 ? (int)(code - Key.Kp0) : (int)code - (int)Key.Key0;
		return number >= 1 && number <= 9;
	}

	private void QueueAttack(Vector2 position)
	{
		Vector3 origin = Camera.ProjectRayOrigin(position);
		Vector3 direction = Camera.ProjectRayNormal(position);
		_actions.Enqueue(() =>
		{
			Node3D target = FindTarget(origin, direction, SelectionMask | BuildingMask);
			if (target != null)
				AttackTargetClicked?.Invoke(target);
			else if (GroundPlane.IntersectsRay(origin, direction) is Vector3 point)
				AttackGroundClicked?.Invoke(point);
		});
	}

	private void QueueSkillTarget(Vector2 position)
	{
		int slot = _skillSlot.Value, generation = _skillGeneration;
		uint? hero = Skills.HeroUnitId;
		Vector3 origin = Camera.ProjectRayOrigin(position);
		Vector3 direction = Camera.ProjectRayNormal(position);
		_actions.Enqueue(() =>
		{
			if (_skillSlot != slot || generation != _skillGeneration || !Skills.CanUse(slot) || Skills.HeroUnitId != hero) return;
			if (Skills.Definition(slot)?.Target == SkillTargetMode.Point)
			{
				if (GroundPlane.IntersectsRay(origin, direction) is not Vector3 point) return;
				SetSkillTargeting(null);
				SkillRequested?.Invoke(new SkillInput(slot, Point: point));
				return;
			}
			Node3D target = FindTarget(origin, direction, SelectionMask | BuildingMask);
			if (!Skills.AcceptsTarget(slot, target)) return;
			SetSkillTargeting(null);
			SkillRequested?.Invoke(new SkillInput(slot, target));
		});
	}

	private void QueueClick(MouseButton button, Vector2 position, bool shift = false, bool sameType = false)
	{
		Vector3 origin = Camera.ProjectRayOrigin(position);
		Vector3 direction = Camera.ProjectRayNormal(position);
		_actions.Enqueue(() =>
		{
			if (button == MouseButton.Left)
				HandleSelection(origin, direction, shift, sameType);
			else
				HandleRightClick(origin, direction);
		});
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!GodotObject.IsInstanceValid(Camera))
		{
			_actions.Clear();
			CancelInput();
			return;
		}

		while (_actions.TryDequeue(out var action))
			action();
	}

	private void HandleSelection(Vector3 origin, Vector3 direction, bool shift, bool sameType)
	{
		// Trees are tall, so they are picked only when no unit or building is under the cursor.
		Node3D target = FindTarget(origin, direction, SelectionMask | BuildingMask) ?? FindTarget(origin, direction, ResourceMask);
		if (target is Unit unit)
		{
			if (shift || sameType) ModifiedUnitSelectionRequested?.Invoke(unit, shift, sameType);
			else UnitClicked?.Invoke(unit);
		}
		else if (target is Building building && !shift)
			BuildingClicked?.Invoke(building);
		else if (target is ResourceNode tree && !shift)
			ResourceClicked?.Invoke(tree);
		else if (!shift)
			SelectionCleared?.Invoke();
	}

	private Node3D FindTarget(Vector3 origin, Vector3 direction, uint mask)
	{
		var query = PhysicsRayQueryParameters3D.Create(
			origin, origin + direction * RayLength);
		query.CollisionMask = mask;
		query.CollideWithAreas = true;
		query.CollideWithBodies = false;

		var hit = Camera.GetWorld3D().DirectSpaceState.IntersectRay(query);

		// 같은 광선에서 가장 먼저 닿은 유닛/건물/자원을 고릅니다.
		if (hit.Count > 0 &&
			hit["collider"].AsGodotObject() is Area3D area &&
			area.GetParent() is Node3D target && (target is Unit or Building or ResourceNode or TributeEventView or ItemCrateView or GoldNuggetView or EtherSourceView) &&
			!target.IsQueuedForDeletion() && target is not Unit { IsDying: true } &&
			(target is not ItemCrateView crate || crate.Available && crate.IsVisibleInTree()) &&
			(target is not GoldNuggetView nugget || nugget.Available && nugget.IsVisibleInTree()) &&
			(target is not EtherSourceView ether || ether.Available && ether.IsVisibleInTree()) &&
			(target is not TributeEventView tribute || tribute.Active && tribute.IsVisibleInTree()))
			return target;
		return null;
	}

	private void HandleRightClick(Vector3 origin, Vector3 direction)
	{
		// 이동 목적지는 Y=0 평면, 대상 판별은 유닛/건물/자원 Area3D를 사용합니다.
		if (GroundPlane.IntersectsRay(origin, direction) is Vector3 point)
		{
			Node3D target = FindTarget(origin, direction, SelectionMask | ResourceMask | BuildingMask | ObjectiveMask);
			ContextClicked?.Invoke(target, point);
		}
	}

	public override void _ExitTree()
	{
		GetWindow().FocusExited -= CancelInput;
		if (GodotObject.IsInstanceValid(Skills))
		{
			Skills.TargetingRequested -= BeginSkillTargeting;
			Skills.AvailabilityChanged -= OnSkillAvailabilityChanged;
		}
		if (GodotObject.IsInstanceValid(Commands))
		{
			Commands.BuildMenuOpened -= OnBuildMenuOpened;
			Commands.AttackRequested -= BeginAttackTargeting;
			Commands.StopRequested -= QueueStop;
			Commands.HoldRequested -= QueueHold;
			Commands.SiegeRequested -= CancelTargeting;
		}
		SetAttackTargeting(false);
		_skillSlot = null;
		UpdateTargetCursor();
		_actions.Clear();
	}
}
