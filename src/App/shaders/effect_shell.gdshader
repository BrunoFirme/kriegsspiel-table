shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_premul_alpha, shadows_disabled;

uniform vec4 colour : source_color = vec4(0.29, 0.64, 1.0, 1.0);
uniform float fill = 0.1;
uniform float rim = 0.8;
uniform float rim_width = 0.4;
uniform float ripple = 0.0;
uniform float ripple_size = 1.0;
uniform float ripple_speed = 1.0;
uniform float glow = 0.0;
uniform float lit = 1.0;
uniform float seed = 0.0;

varying vec3 world_at;

float hash(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	vec3 u = f * f * (3.0 - 2.0 * f);
	float near = mix(mix(hash(i), hash(i + vec3(1.0, 0.0, 0.0)), u.x), mix(hash(i + vec3(0.0, 1.0, 0.0)), hash(i + vec3(1.0, 1.0, 0.0)), u.x), u.y);
	float far = mix(mix(hash(i + vec3(0.0, 0.0, 1.0)), hash(i + vec3(1.0, 0.0, 1.0)), u.x), mix(hash(i + vec3(0.0, 1.0, 1.0)), hash(i + vec3(1.0, 1.0, 1.0)), u.x), u.y);
	return mix(near, far, u.z);
}

void vertex() {
	world_at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	float edge = pow(1.0 - facing, mix(6.0, 0.8, rim_width));
	vec3 p = world_at / max(ripple_size, 0.001) + vec3(seed);
	float t = TIME * ripple_speed;
	float slow = noise(p * 1.4 + vec3(0.0, t * 0.3, t * 0.12));
	float sheen = smoothstep(0.35, 0.85, noise(p * 0.8 + vec3(t * 0.22, 0.0, -t * 0.15)));
	float threads = pow(1.0 - abs(sin(slow * 9.0 + p.y * 2.2 - t * 1.3)), 7.0);
	float sweep = pow(1.0 - abs(sin(p.y * 1.7 + slow * 1.5 - t * 0.9)), 3.0);
	float shimmer = threads * (0.3 + 0.7 * sheen) + 0.25 * sweep * sheen;
	float veil = fill * (0.75 + 0.5 * slow) + rim * edge + ripple * shimmer * (0.45 + 0.55 * edge);
	float shown = clamp(veil * colour.a * lit, 0.0, 1.0);
	ALBEDO = colour.rgb * shown * (1.0 + glow);
	ALPHA = shown;
}
