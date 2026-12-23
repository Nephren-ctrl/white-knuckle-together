using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhiteKnuckleTogether {
    [DefaultExecutionOrder(WKTPlayerSync.EXECUTION_ORDER + 1)]
    internal sealed class WKTRemotePlayer : MonoBehaviour {
        public const float BODY_WIDTH_SCALE = 0.75f;
        private const float c_head_height = 0.45f;
        private const float c_controller_radius = 0.3f;
        private const float c_visor_width = 0.35f;
        private const float c_visor_height = 0.12f;
        private const float c_visor_depth = 0.15f;
        private const float c_hand_radius = 0.15f;
        private const float c_hand_rest_gap = 0.05f;
        private const float c_hand_rest_drop = 0.12f;
        private const float c_hand_reach_duration = 0.12f;
        private const float c_lamp_follow_rate = 8f;
        private const int c_gib_count = 14;
        private const float c_gib_size = 0.14f;
        private const float c_gib_speed = 6f;
        private const float c_gib_lifetime = 10f;
        private const int c_gib_blood = 120;
        private const string c_gib_particle = "blood-regular-small";
        private const string c_gib_layer = "Interactable Only World Collide";
        private static readonly Vector3 s_aimOffset = new(0.3f, -0.25f, 0.55f);
        private static readonly Vector3 s_openOffset = new(0.2f, -0.1f, 1.1f);
        private static readonly Color s_openColor = new(0.3f, 1f, 0.35f);
        private const string c_retro_shader = "WKT_RetroUnlit";
        private static readonly string[] s_shaderNames = { "Unlit/Color", "Sprites/Default" };
        private static readonly int s_srcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int s_dstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int s_zWriteId = Shader.PropertyToID("_ZWrite");
        private static readonly Color s_bodyColor = new(0.5f, 0.5f, 0.5f);
        private static readonly Color s_visorColor = new(0.15f, 0.15f, 0.15f);
        private static readonly Color s_spentColor = Color.red;
        private static Shader? s_shader;
        private static bool s_isRetroShader;
        private const float c_ghost_alpha = 0.15f;
        private const float c_ghost_fade_rate = 0.5f;
        private const string c_ghost_shader = "Sprites/Default";
        private static bool s_shaderResolved;
        private readonly RemoteHand m_leftHand = new();
        private readonly RemoteHand m_rightHand = new();
        private Transform m_body = null!;
        private Transform m_head = null!;
        private Transform m_headModel = null!;
        private Transform m_visor = null!;
        private WKTRemotePlayerAudio m_audio = null!;
        private WKTPlayerProxy? m_proxy;
        private Material? m_bodyMaterial;
        private Material? m_headMaterial;
        private Material? m_visorMaterial;
        private Vector3 m_handRestOffset;
        private float m_scale = 1f;
        private float m_bodyCenter;
        private float m_bodyHalfHeight;
        private float m_createdTime;
        private float m_alpha = 1f;
        private Transform? m_ghostHead;
        private Material? m_ghostMaterial;
        private float m_ghostAlpha;
        private CL_Lamp? m_lamp;
        private string m_lampPrefab = string.Empty;
        private WKTPlayerLightState m_light;
        private WKTPlayerBodyState m_shape;
        private float m_baseScale;
        private float m_baseStandingHeight;
        private float m_baseCrouchHeight;
        private float m_size = 1f;
        private float m_standingHeight;
        private float m_crouchHeight;
        private float m_radius;
        private float m_headHeight;
        private Vector2 m_headOffset;
        private float m_eyeHeight;
        private int m_crouch = -1;
        private int m_health = -1;
        private bool m_leftHanging;
        private bool m_rightHanging;
        private bool m_isVisible = true;
        private bool m_hasApplied;

        public byte PlayerId { get; private set; }
        public string DisplayName { get; private set; } = string.Empty;
        public Transform Head => m_head;
        public Vector3 BodyCenter => transform.position + transform.up * m_bodyCenter;
        public bool IsShown => m_isVisible;
        public bool IsPresent { get; set; } = true;
        public float ShownSince => Time.time - m_createdTime;

        [UsedImplicitly]
        private void LateUpdate() {
            if (m_lamp == null) return;
            var lampTransform = m_lamp.transform;
            lampTransform.position = transform.TransformPoint(new Vector3(0f, m_eyeHeight, 0f));
            lampTransform.rotation = Quaternion.Lerp(lampTransform.rotation, m_head.rotation, Time.deltaTime * c_lamp_follow_rate);
            m_lamp.intensity = m_isVisible ? m_light.Intensity : 0f;
            m_lamp.animAmplitude = m_light.FlickerAmplitude;
            m_lamp.animSpeed = m_light.FlickerSpeed;
            m_lamp.MoveToFrontOfQueue();
        }

        [UsedImplicitly]
        private void OnDestroy() {
            if (m_lamp != null)
                Destroy(m_lamp.gameObject);
            DestroyMaterial(m_bodyMaterial);
            DestroyMaterial(m_headMaterial);
            DestroyMaterial(m_visorMaterial);
            DestroyMaterial(m_ghostMaterial);
            DestroyMaterial(m_leftHand.material);
            DestroyMaterial(m_rightHand.material);
        }

        private static GameObject? CreateItemVisual(string prefabName, Transform parent, List<WKTOutlinePart> outlines) {
            Item_Object? prefab;
            try {
                prefab = CL_AssetManager.GetItemObjectPrefab(prefabName);
            }
            catch (System.Exception) {
                prefab = null;
            }
            if (prefab == null) return null;
            var holder = new GameObject("Held " + prefabName);
            holder.SetActive(false);
            holder.transform.SetParent(parent, false);
            var copy = Instantiate(prefab.gameObject, holder.transform, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;
            WKTHeldItemPose.Apply(prefabName, prefab, copy.transform);
            StripToVisuals(copy, outlines);
            holder.SetActive(true);
            return holder;
        }

        private static void StripToVisuals(GameObject root, List<WKTOutlinePart> outlines) {
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                DestroyImmediate(behaviour);
            foreach (var joint in root.GetComponentsInChildren<Joint>(true))
                DestroyImmediate(joint);
            foreach (var body in root.GetComponentsInChildren<Rigidbody>(true))
                DestroyImmediate(body);
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                DestroyImmediate(collider);
            foreach (var source in root.GetComponentsInChildren<AudioSource>(true))
                DestroyImmediate(source);
            foreach (var light in root.GetComponentsInChildren<Light>(true))
                DestroyImmediate(light);
            WKTItemOutline.HideOutlines(root, outlines);
            foreach (var particles in root.GetComponentsInChildren<ParticleSystem>(true)) {
                var emission = particles.emission;
                emission.enabled = false;
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (particles.TryGetComponent<ParticleSystemRenderer>(out var particleRenderer))
                    particleRenderer.enabled = false;
            }
        }

        public static WKTRemotePlayer Create(WKTPlayer player, ENT_Player localPlayer, string? voices) {
            var root = new GameObject(string.Format("{0} ({1})", nameof(WKTRemotePlayer), player.Id));
            var remote = root.AddComponent<WKTRemotePlayer>();
            remote.PlayerId = player.Id;
            remote.m_baseScale = localPlayer.playerScale;
            remote.m_baseStandingHeight = localPlayer.standingHeight;
            remote.m_baseCrouchHeight = localPlayer.crouchHeight;
            remote.m_createdTime = Time.time;
            remote.m_body = CreatePrimitive(PrimitiveType.Capsule, root.transform, s_bodyColor, out remote.m_bodyMaterial);
            remote.m_head = new GameObject("Head").transform;
            remote.m_head.SetParent(root.transform, false);
            remote.m_headModel = CreatePrimitive(PrimitiveType.Cube, remote.m_head, s_bodyColor, out remote.m_headMaterial);
            remote.m_visor = CreatePrimitive(PrimitiveType.Cube, remote.m_head, s_visorColor, out remote.m_visorMaterial);
            remote.m_leftHand.Initialize(root.transform, "Left Hand");
            remote.m_rightHand.Initialize(root.transform, "Right Hand");
            remote.DisplayName = player.friend.Name ?? string.Empty;
            remote.m_crouch = 0;
            remote.m_shape = new WKTPlayerBodyState(player.Id, 0f, 0f, null);
            remote.ApplyShape();
            remote.m_audio = new WKTRemotePlayerAudio(root, localPlayer);
            remote.m_audio.SetVoices(voices);
            return remote;
        }

        public void SetBody(in WKTPlayerBodyState body) {
            if (!body.HasVoicePerks(m_shape.VoicePerks))
                m_audio.SetPerkVoices(body.VoicePerks);
            var reshape = !body.HasSameShape(m_shape);
            m_shape = body;
            if (reshape)
                ApplyShape();
        }

        private void ApplyShape() {
            m_size = 1f + m_shape.ScaleBuff;
            m_scale = m_baseScale * m_size;
            m_standingHeight = m_baseStandingHeight * m_scale;
            m_crouchHeight = m_baseCrouchHeight * m_scale;
            m_radius = (c_controller_radius + m_shape.WidthBuff) * m_scale * BODY_WIDTH_SCALE;
            m_headHeight = c_head_height * m_scale;
            var headSize = WKTAvatarShape.GetHeadSize(m_radius);
            m_headModel.localScale = Vector3.one * headSize;
            m_visor.localPosition = new Vector3(0f, 0f, headSize * 0.5f);
            m_visor.localScale = new Vector3(c_visor_width, c_visor_height, c_visor_depth) * m_size;
            if (m_ghostHead != null)
                m_ghostHead.localScale = Vector3.one * headSize;
            m_handRestOffset.x = m_radius + (c_hand_radius + c_hand_rest_gap) * m_size;
            m_leftHand.SetSize(m_size);
            m_rightHand.SetSize(m_size);
            SetCrouch((byte)m_crouch);
        }

        public void Apply(in WKTPlayerPose pose, float worldOffset, bool grabAssists) {
            var position = pose.Position;
            position.y += worldOffset;
            var teleported = m_hasApplied && (position - transform.position).sqrMagnitude > WKTSnapshotBuffer.TELEPORT_DISTANCE * WKTSnapshotBuffer.TELEPORT_DISTANCE;
            m_hasApplied = true;
            IsGrounded = pose.Grounded;
            m_leftHanging = pose.Left.IsHanging;
            m_rightHanging = pose.Right.IsHanging;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, pose.Yaw, 0f));
            m_head.localRotation = Quaternion.Euler(pose.Pitch, 0f, 0f);
            m_headOffset = WKTAvatarShape.GetHeadOffset(pose.Pitch, m_radius);
            if (pose.Crouch != m_crouch)
                SetCrouch(pose.Crouch);
            else
                PlaceHead();
            if (pose.Health != m_health) {
                m_health = pose.Health;
                var color = WithAlpha(Color.Lerp(s_spentColor, s_bodyColor, WKTAvatarShape.GetSpentBlend(pose.HealthPercent)), m_alpha);
                m_bodyMaterial!.color = color;
                m_headMaterial!.color = color;
            }
            var reach = Time.deltaTime / c_hand_reach_duration;
            var restOffset = m_handRestOffset;
            var aimOffset = s_aimOffset * m_scale;
            var openOffset = s_openOffset * m_scale;
            var aimRotation = m_head.rotation;
            m_rightHand.Apply(pose.Right, transform.TransformPoint(restOffset), m_head.TransformPoint(aimOffset), m_head.TransformPoint(openOffset),
                aimRotation, worldOffset, reach, teleported, grabAssists);
            restOffset.x = -restOffset.x;
            aimOffset.x = -aimOffset.x;
            openOffset.x = -openOffset.x;
            m_leftHand.Apply(pose.Left, transform.TransformPoint(restOffset), m_head.TransformPoint(aimOffset), m_head.TransformPoint(openOffset),
                aimRotation, worldOffset, reach, teleported, grabAssists);
            if (IsPresent)
                m_audio.Apply(pose, Time.deltaTime);
        }

        public void Explode() {
            var origin = BodyCenter;
            try {
                FXManager.PlayParticle(c_gib_particle, origin, c_gib_blood);
            }
            catch (System.Exception) {
            }
            var layer = LayerMask.NameToLayer(c_gib_layer);
            for (var i = 0; i < c_gib_count; i++) {
                var gib = CreatePrimitive(PrimitiveType.Cube, null, Color.Lerp(s_spentColor, s_bodyColor, Random.value * 0.4f), out var material, true);
                var offset = Random.insideUnitSphere * m_radius;
                offset.y = (Random.value - 0.5f) * m_bodyHalfHeight * 2f;
                gib.position = origin + offset;
                gib.rotation = Random.rotation;
                gib.localScale = Vector3.one * (c_gib_size * m_scale * Random.Range(0.6f, 1.4f));
                if (layer >= 0)
                    gib.gameObject.layer = layer;
                var body = gib.gameObject.AddComponent<Rigidbody>();
                body.linearVelocity = (offset.normalized + Vector3.up * 0.8f) * (c_gib_speed * Random.Range(0.5f, 1f));
                body.angularVelocity = Random.insideUnitSphere * 10f;
                Destroy(gib.gameObject, c_gib_lifetime + Random.value);
                Destroy(material, c_gib_lifetime + 1.5f);
            }
        }

        public void SetVisible(bool visible) {
            if (visible == m_isVisible) return;
            m_isVisible = visible;
            m_body.gameObject.SetActive(visible);
            m_head.gameObject.SetActive(visible);
            m_leftHand.SetVisible(visible);
            m_rightHand.SetVisible(visible);
        }

        public void SetVoices(string? voices) => m_audio.SetVoices(voices);

        public void MakeGhost() {
            if (!CanBeSeeThrough()) return;
            m_alpha = c_ghost_alpha;
            m_leftHand.alpha = c_ghost_alpha;
            m_rightHand.alpha = c_ghost_alpha;
            foreach (var material in new[] { m_bodyMaterial, m_headMaterial, m_visorMaterial, m_leftHand.material, m_rightHand.material }) {
                if (material == null) continue;
                MakeSeeThrough(material);
                material.color = WithAlpha(material.color, c_ghost_alpha);
            }
        }

        public void SetGhostHead(Vector3 position, float alpha) {
            if (m_ghostHead == null) {
                if (alpha <= 0f || !CanBeSeeThrough()) return;
                m_ghostHead = CreatePrimitive(PrimitiveType.Cube, transform, WithAlpha(WKTPlayerColors.Get(PlayerId), 0f), out m_ghostMaterial);
                m_ghostHead.name = "Ghost Head";
                m_ghostHead.localScale = Vector3.one * WKTAvatarShape.GetHeadSize(m_radius);
                MakeSeeThrough(m_ghostMaterial);
            }
            m_ghostAlpha = Mathf.MoveTowards(m_ghostAlpha, alpha, Time.unscaledDeltaTime * c_ghost_fade_rate);
            var shown = m_ghostAlpha > 0f;
            if (m_ghostHead.gameObject.activeSelf != shown)
                m_ghostHead.gameObject.SetActive(shown);
            if (!shown) return;
            m_ghostMaterial!.color = WithAlpha(m_ghostMaterial.color, m_ghostAlpha);
            var camera = Camera.main;
            var facing = camera != null ? camera.transform.position - position : Vector3.forward;
            facing.y = 0f;
            m_ghostHead.SetPositionAndRotation(position, facing.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(facing) : Quaternion.identity);
        }

        private static bool CanBeSeeThrough() => (GetShader() != null && s_isRetroShader) || Shader.Find(c_ghost_shader) != null;

        private static void MakeSeeThrough(Material material) {
            if (GetShader() != null && s_isRetroShader) {
                material.SetFloat(s_srcBlendId, (float)BlendMode.SrcAlpha);
                material.SetFloat(s_dstBlendId, (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat(s_zWriteId, 0f);
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else
                material.shader = Shader.Find(c_ghost_shader);
        }

        private static Color WithAlpha(Color color, float alpha) {
            color.a = alpha;
            return color;
        }

        public void SetLight(in WKTPlayerLightState state) {
            m_light = state;
            if (state.Prefab == m_lampPrefab) return;
            m_lampPrefab = state.Prefab;
            if (m_lamp != null)
                Destroy(m_lamp.gameObject);
            m_lamp = state.IsOn ? CreateLamp(state.Prefab, m_head) : null;
        }

        private static CL_Lamp? CreateLamp(string prefabName, Transform head) {
            Item_Object_Flashlight? flashlight;
            try {
                flashlight = CL_AssetManager.GetItemObjectPrefab(prefabName) as Item_Object_Flashlight;
            }
            catch (System.Exception) {
                flashlight = null;
            }
            if (flashlight == null || flashlight.lamp == null) return null;
            var holder = new GameObject("Remote Flashlight");
            holder.SetActive(false);
            var copy = Instantiate(flashlight.lamp.gameObject, holder.transform, false);
            copy.transform.SetParent(null, false);
            copy.transform.SetPositionAndRotation(head.position, head.rotation);
            Destroy(holder);
            copy.SetActive(true);
            return copy.GetComponent<CL_Lamp>();
        }

        public Vector3 GetHandPosition(int hand) => hand == 0 ? m_leftHand.Position : m_rightHand.Position;

        public void SetHeldOutline(int hand, bool shown) => (hand == 0 ? m_leftHand : m_rightHand).SetOutlined(shown);

        public Vector3 GetOpenHandPoint(int hand) {
            var offset = s_openOffset * m_scale;
            if (hand == 0)
                offset.x = -offset.x;
            return m_head.TransformPoint(offset);
        }

        public bool TryGetBody(out Vector3 center, out float bottom, out float top, out float radius) {
            center = transform.position;
            radius = m_radius;
            bottom = center.y + m_bodyCenter - m_bodyHalfHeight;
            top = bottom + m_bodyHalfHeight * 2f;
            return m_isVisible && IsPresent && m_alpha >= 1f;
        }

        public bool IsGrounded { get; private set; }

        public bool IsHandHanging(int hand) => hand == 0 ? m_leftHanging : m_rightHanging;

        public bool IsHandOpen(int hand) => hand == 0 ? m_leftHand.IsOpen : m_rightHand.IsOpen;

        public void SetHeldItems(in WKTHeldItemsState state) {
            m_leftHand.SetItem(state.Left, transform);
            m_rightHand.SetItem(state.Right, transform);
        }

        public WKTPlayerProxy EnsureProxy(ENT_Player localPlayer) {
            if (m_proxy != null) return m_proxy;
            m_proxy = WKTPlayerProxy.Create(transform, PlayerId, localPlayer);
            ShapeProxy();
            return m_proxy;
        }

        public void DestroyProxy() {
            if (m_proxy == null) return;
            Destroy(m_proxy.gameObject);
            m_proxy = null;
        }

        private void SetCrouch(byte crouch) {
            m_crouch = crouch;
            var height = Mathf.Lerp(m_standingHeight, m_crouchHeight, WKTFraction.ToFloat(crouch));
            var shrink = height - m_standingHeight;
            var center = shrink * 0.5f;
            var feet = center - height * 0.5f;
            m_eyeHeight = m_headHeight + shrink;
            WKTAvatarShape.GetTorso(feet, m_eyeHeight, m_radius, out var torsoCenter, out var torsoHeight);
            m_body.localPosition = new Vector3(0f, torsoCenter, 0f);
            m_body.localScale = new Vector3(m_radius * 2f, torsoHeight * 0.5f, m_radius * 2f);
            m_bodyCenter = center;
            m_bodyHalfHeight = height * 0.5f;
            m_handRestOffset.y = center - height * c_hand_rest_drop;
            PlaceHead();
            ShapeProxy();
        }

        private void ShapeProxy() {
            if (m_proxy != null)
                m_proxy.SetShape(m_radius / BODY_WIDTH_SCALE, m_bodyHalfHeight * 2f, m_bodyCenter, m_eyeHeight);
        }

        private void PlaceHead() => m_head.localPosition = new Vector3(0f, m_eyeHeight + m_headOffset.x, m_headOffset.y);

        private static Transform CreatePrimitive(PrimitiveType type, Transform? parent, Color color, out Material material, bool keepCollider = false) {
            var primitive = GameObject.CreatePrimitive(type);
            if (!keepCollider)
                DestroyImmediate(primitive.GetComponent<Collider>());
            var renderer = primitive.GetComponent<Renderer>();
            var shader = GetShader();
            material = shader != null ? new Material(shader) : new Material(renderer.sharedMaterial);
            material.color = color;
            renderer.sharedMaterial = material;
            var primitiveTransform = primitive.transform;
            primitiveTransform.SetParent(parent, false);
            return primitiveTransform;
        }

        private static Shader? GetShader() {
            if (s_shaderResolved) return s_shader;
            s_shaderResolved = true;
            if (WKTAssets.TryLoadShader(c_retro_shader, out var retro)) {
                s_shader = retro;
                s_isRetroShader = true;
                return s_shader;
            }
            foreach (var name in s_shaderNames) {
                s_shader = Shader.Find(name);
                if (s_shader != null) return s_shader;
            }
            WKT.Instance.Logger.LogWarning("Found no unlit shader for remote players. They may render dark.");
            return null;
        }

        private static void DestroyMaterial(Material? material) {
            if (material != null)
                Destroy(material);
        }

        public bool TryHit(in Ray ray, out Vector3 point, out float along) {
            var up = transform.up;
            var center = BodyCenter;
            var bottom = center - up * Mathf.Max(0f, m_bodyHalfHeight - m_radius);
            var top = center + up * Mathf.Max(0f, m_bodyHalfHeight - m_radius);
            WKTRayMath.ClosestPoints(ray.origin, ray.direction, bottom, top, out along, out point, out var onRay);
            return along > 0f && (onRay - point).sqrMagnitude <= (m_radius * 1.5f) * (m_radius * 1.5f);
        }

        private sealed class RemoteHand {
            public Material? material;
            public float alpha = 1f;
            private Transform m_transform = null!;
            private float m_reach;
            private Vector3 m_grabPoint;
            private int m_stamina = -1;
            private float m_aim;
            private float m_open;
            private bool m_shownOpen;
            private readonly List<WKTOutlinePart> m_outlines = new();
            private GameObject? m_item;
            private string m_itemName = string.Empty;
            private bool m_outlined;

            public void Initialize(Transform parent, string name) {
                m_transform = CreatePrimitive(PrimitiveType.Sphere, parent, s_bodyColor, out material);
                m_transform.name = name;
                SetSize(1f);
            }

            public void SetSize(float size) {
                m_transform.localScale = Vector3.one * (c_hand_radius * 2f * size);
            }

            public Vector3 Position => m_transform.position;
            public bool IsOpen { get; private set; }

            public void SetVisible(bool visible) {
                m_transform.gameObject.SetActive(visible);
                if (m_item != null)
                    m_item.SetActive(visible);
            }

            public void SetItem(string prefabName, Transform parent) {
                if (prefabName == m_itemName) return;
                m_itemName = prefabName;
                if (m_item != null)
                    Destroy(m_item);
                m_outlines.Clear();
                m_item = string.IsNullOrEmpty(prefabName) ? null : CreateItemVisual(prefabName, parent, m_outlines);
                if (m_outlined) {
                    foreach (var part in m_outlines)
                        part.Show(true);
                }
                if (m_item != null)
                    m_item.SetActive(m_transform.gameObject.activeSelf);
            }

            public void SetOutlined(bool shown) {
                if (shown == m_outlined) return;
                m_outlined = shown;
                foreach (var part in m_outlines)
                    part.Show(shown);
            }

            public void Apply(in WKTHandPose pose, Vector3 restPoint, Vector3 aimPoint, Vector3 openPoint, Quaternion aimRotation, float worldOffset,
                float reach, bool snap, bool grabAssists) {
                IsOpen = grabAssists && pose.IsOpen;
                if (pose.IsGrabbing)
                    m_grabPoint = pose.Position;
                if (snap)
                    reach = 1f;
                m_reach = Mathf.MoveTowards(m_reach, pose.IsGrabbing ? 1f : 0f, reach);
                m_aim = Mathf.MoveTowards(m_aim, pose.IsReaching ? 1f : 0f, reach);
                m_open = Mathf.MoveTowards(m_open, IsOpen ? 1f : 0f, reach);
                var grabPoint = m_grabPoint;
                grabPoint.y += worldOffset;
                var heldOut = Vector3.Lerp(aimPoint, openPoint, Mathf.SmoothStep(0f, 1f, m_open));
                var free = Vector3.Lerp(restPoint, heldOut, Mathf.SmoothStep(0f, 1f, m_aim));
                m_transform.position = Vector3.Lerp(free, grabPoint, Mathf.SmoothStep(0f, 1f, m_reach));
                if (m_item != null)
                    m_item.transform.SetPositionAndRotation(m_transform.position, aimRotation);
                if (pose.Stamina == m_stamina && IsOpen == m_shownOpen) return;
                m_stamina = pose.Stamina;
                m_shownOpen = IsOpen;
                material!.color = WithAlpha(Color.Lerp(s_spentColor, IsOpen ? s_openColor : s_bodyColor, WKTAvatarShape.GetSpentBlend(pose.StaminaPercent)), alpha);
            }
        }
    }
}
