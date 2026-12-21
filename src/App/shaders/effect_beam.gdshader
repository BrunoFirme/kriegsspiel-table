shader_type spatial;
render_mode unshaded, cull_front, depth_test_disabled, depth_draw_never, blend_premul_alpha, shadows_disabled, skip_vertex_transform;

uniform vec3 from_point = vec3(0.0, 0.2, 1.0);
uniform vec3 to_point = vec3(0.0, 0.2, -1.0);
uniform float width = 0.3;
uniform float core = 0.25;
uniform vec4 colour : source_color = vec4(0.35, 0.52, 1.0, 1.0);
uniform vec4 core_colour : source_color = vec4(1.0);
uniform float glow = 1.0;
uniform float body = 0.5;
uniform float flicker = 0.0;
uniform float haze = 0.0;
uniform float run = 1.0;
uniform float fade_in = 0.0;
uniform float fade_out = 0.0;
uniform float widen = 0.0;
uniform float lit = 1.0;
uniform float seed = 0.0;
uniform sampler2D depth_seen : hint_depth_texture, filter_nearest, repeat_disable;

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

void vertex() {
	vec3 a = (MODEL_MATRIX * vec4(from_point, 1.0)).xyz;
	vec3 b = (MODEL_MATRIX * vec4(to_point, 1.0)).xyz;
	vec3 axis = b - a;
	float span = length(axis);
	axis = span > 0.0001 ? axis / span : vec3(0.0, 0.0, -1.0);
	vec3 lean = abs(axis.y) < 0.99 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
	vec3 across = normalize(cross(axis, lean));
	vec3 over = cross(axis, across);
	float reach = width * max(1.0, 1.0 + widen) * 0.5;
	vec3 at = a + axis * ((VERTEX.z + 0.5) * (span + 2.0 * reach) - reach) + across * VERTEX.x * 2.0 * reach + over * VERTEX.y * 2.0 * reach;
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz;
	NORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	vec3 a = (VIEW_MATRIX * MODEL_MATRIX * vec4(from_point, 1.0)).xyz;
	vec3 b = (VIEW_MATRIX * MODEL_MATRIX * vec4(to_point, 1.0)).xyz;
	float span = max(length(b - a), 0.0001);
	vec3 axis = (b - a) / span;
	bool level = PROJECTION_MATRIX[3][3] > 0.5;
	vec3 eye = level ? vec3(VERTEX.xy, 0.0) : vec3(0.0);
	vec3 sight = level ? vec3(0.0, 0.0, -1.0) : normalize(VERTEX);
	vec4 seen = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, textureLod(depth_seen, SCREEN_UV, 0.0).r, 1.0);
	seen.xyz /= seen.w;
	float far = level ? -seen.z : length(seen.xyz);
	vec3 apart = eye - a;
	float turn = dot(sight, axis);
	float open = 1.0 - turn * turn;
	float t = open > 0.00001 ? (turn * dot(axis, apart) - dot(sight, apart)) / open : 0.0;
	t = clamp(t, 0.0, far);
	float s = clamp(dot(eye + sight * t - a, axis), 0.0, span);
	t = clamp(dot(a + axis * s - eye, sight), 0.0, far);
	vec3 near = eye + sight * t;
	s = clamp(dot(near - a, axis), 0.0, span);
	float y = s / span;
	float wide = width * max(1.0 + widen * y, 0.02);
	float x = clamp(length(near - (a + axis * s)) / (wide * 0.5), 0.0, 1.0);
	float edge = 1.0 - smoothstep(0.0, 1.0, x);
	float halo = edge * edge;
	float heart = 1.0 - smoothstep(core * 0.35, core, x);
	float ends = smoothstep(0.0, max(fade_in, 0.0001), y) * smoothstep(0.0, max(fade_out, 0.0001), 1.0 - y);
	float drift = TIME * run;
	float wisps = noise(vec2(s * 1.3 - drift * 2.2, x * 2.0 + seed)) * 0.6 + noise(vec2(s * 4.1 - drift * 5.0, seed + 7.3)) * 0.4;
	float streaks = mix(1.0, 0.45 + 1.1 * wisps, haze);
	float beat = noise(vec2(TIME * 23.0, seed)) * 0.6 + noise(vec2(TIME * 7.0, seed + 3.1)) * 0.4;
	float steady = 1.0 - flicker * beat;
	float shown = ends * steady * lit;
	float veil = halo * streaks * shown * colour.a;
	float bright = heart * shown * core_colour.a;
	float solid = clamp(veil * body + bright * body, 0.0, 1.0);
	ALBEDO = colour.rgb * veil * (body + glow) + core_colour.rgb * bright * (body + glow);
	ALPHA = solid;
}
