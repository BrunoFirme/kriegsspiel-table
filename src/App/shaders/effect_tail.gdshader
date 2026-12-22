shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_premul_alpha, shadows_disabled, skip_vertex_transform;

uniform float cycle = 0.0;
uniform float seconds = 1.0;
uniform float width = 0.1;
uniform float widens = 0.0;
uniform sampler2D across_look : source_color, filter_linear, repeat_disable;
uniform int pattern = 0;
uniform float strength = 0.0;
uniform float pattern_size = 1.0;
uniform float run = 0.0;
uniform vec3 shade = vec3(1.0);
uniform float glow = 1.0;
uniform float body = 0.0;
uniform float wavy = 0.0;
uniform float rise = 0.0;
uniform vec3 wind = vec3(0.0);
uniform float arc = 0.0;
uniform float drop = 1.0;
uniform float ease = 1.0;
uniform float wobble = 0.0;

const float WOBBLE_WAVES = 9.0;
const float STEP = 0.01;

varying float aged;
varying float across;
varying float along;
varying float lane;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

vec3 flown(vec3 from, vec3 to, float u, float phase) {
	float gone = 1.0 - pow(1.0 - u, ease);
	float down = pow(u, drop);
	vec3 p = vec3(mix(from.x, to.x, gone), mix(from.y, to.y, down) + arc * 4.0 * u * (1.0 - u), mix(from.z, to.z, gone));
	vec3 way = vec3(to.x - from.x, 0.0, to.z - from.z);
	float far = length(way);
	vec3 side = far > 0.0001 ? cross(way / far, vec3(0.0, 1.0, 0.0)) : vec3(1.0, 0.0, 0.0);
	return p + side * sin(u * WOBBLE_WAVES + phase) * wobble * (1.0 - u);
}

vec3 drifted(vec3 p, float age, float phase, float path) {
	vec3 sway = vec3(noise(vec2(path * 1.7, phase)) - 0.5, 0.0, noise(vec2(path * 1.7, phase + 19.0)) - 0.5);
	return p + wind * age + vec3(0.0, rise * age, 0.0) + sway * wavy * min(age, seconds) * 2.0;
}

void vertex() {
	vec3 from = VERTEX;
	vec3 to = CUSTOM0.xyz;
	float starts = CUSTOM0.w;
	float flight = max(CUSTOM1.x, 0.001);
	float phase = CUSTOM1.y;
	float k = CUSTOM1.z;
	float side_of = CUSTOM1.w;
	float since = cycle - starts;
	float head = clamp(since, 0.0, flight);
	float oldest = clamp(since - seconds, 0.0, flight);
	float born = mix(head, oldest, k);
	float age = max(since - born, 0.0);
	float u = born / flight;
	vec3 here = drifted(flown(from, to, u, phase), age, phase, u * flight);
	float next = min(u + STEP, 1.0);
	float before = max(next - STEP * 2.0, 0.0);
	vec3 ahead = drifted(flown(from, to, next, phase), age, phase, next * flight) - drifted(flown(from, to, before, phase), age, phase, before * flight);
	vec3 at = (MODEL_MATRIX * vec4(here, 1.0)).xyz;
	vec3 heading = (MODEL_MATRIX * vec4(ahead, 0.0)).xyz;
	float moved = length(heading);
	heading = moved > 0.00001 ? heading / moved : vec3(0.0, -1.0, 0.0);
	bool level = PROJECTION_MATRIX[3][3] > 0.5;
	vec3 to_eye = level ? -CAMERA_DIRECTION_WORLD : normalize(CAMERA_POSITION_WORLD - at);
	vec3 side = cross(heading, to_eye);
	float turned = length(side);
	side = turned > 0.001 ? side / turned : vec3(1.0, 0.0, 0.0);
	float shown = since >= 0.0 && head > oldest ? 1.0 : 0.0;
	float wide = width * (1.0 + widens * age / max(seconds, 0.001)) * shown;
	at += side * side_of * wide * 0.5;
	aged = age / max(seconds, 0.001);
	across = side_of;
	along = u * flight;
	lane = phase;
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz;
	NORMAL = (VIEW_MATRIX * vec4(to_eye, 0.0)).xyz;
}

void fragment() {
	vec4 look = texture(across_look, vec2(clamp(abs(across), 0.0, 1.0), 0.5));
	float left = clamp(1.0 - aged, 0.0, 1.0);
	float fade = left * sqrt(left) * smoothstep(0.0, 0.02, aged + 0.02);
	float mark = 1.0;
	float drift = TIME * run;
	float far = along / max(pattern_size, 0.001);
	if (pattern == 1) {
		float wisps = noise(vec2(far * 1.3 - drift * 2.2, abs(across) * 2.0 + lane)) * 0.6 + noise(vec2(far * 4.1 - drift * 5.0, lane + 7.3)) * 0.4;
		mark = mix(1.0, 0.45 + 1.1 * wisps, strength);
	} else if (pattern == 2) {
		float grain = noise(vec2(far * 5.0, lane * 3.0 + across * 1.5)) * 0.65 + noise(vec2(far * 13.0, lane)) * 0.35;
		mark = mix(1.0, smoothstep(strength * (0.25 + 0.6 * aged), 1.0, grain + 0.35), strength);
	} else if (pattern == 3) {
		float gap = fract(far - drift);
		mark = 1.0 - strength * smoothstep(0.42, 0.5, gap) * (1.0 - smoothstep(0.92, 1.0, gap));
	}
	float shown = clamp(fade * mark * look.a, 0.0, 1.0);
	ALBEDO = look.rgb * shown * (body * shade + glow);
	ALPHA = shown * body;
}
