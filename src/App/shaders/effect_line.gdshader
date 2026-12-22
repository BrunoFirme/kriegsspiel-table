shader_type spatial;
render_mode unshaded, cull_front, depth_test_disabled, depth_draw_never, blend_premul_alpha, shadows_disabled, skip_vertex_transform;

const int MOST = 32;

uniform vec3 points[32];
uniform int count = 2;
uniform vec3 box_middle = vec3(0.0);
uniform vec3 box_size = vec3(1.0);
uniform float width = 0.3;
uniform sampler2D across_look : source_color, filter_linear, repeat_disable;
uniform int pattern = 0;
uniform float strength = 0.0;
uniform float pattern_size = 1.0;
uniform float run = 1.0;
uniform float glow = 1.0;
uniform float body = 0.5;
uniform vec3 shade = vec3(1.0);
uniform vec3 tint = vec3(1.0);
uniform float flicker = 0.0;
uniform float soft_start = 0.0;
uniform float soft_end = 0.0;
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
	vec3 at = (MODEL_MATRIX * vec4(box_middle + VERTEX * box_size, 1.0)).xyz;
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz;
	NORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	bool level = PROJECTION_MATRIX[3][3] > 0.5;
	vec3 eye = level ? vec3(VERTEX.xy, 0.0) : vec3(0.0);
	vec3 sight = level ? vec3(0.0, 0.0, -1.0) : normalize(VERTEX);
	vec4 seen = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, textureLod(depth_seen, SCREEN_UV, 0.0).r, 1.0);
	seen.xyz /= seen.w;
	float far = level ? -seen.z : length(seen.xyz);
	mat4 to_view = VIEW_MATRIX * MODEL_MATRIX;
	float nearest = 1.0e9;
	float found = 0.0;
	float walked = 0.0;
	vec3 a = (to_view * vec4(points[0], 1.0)).xyz;
	int last = min(count, MOST);
	for (int i = 1; i < last; i++) {
		vec3 b = (to_view * vec4(points[i], 1.0)).xyz;
		float span = max(length(b - a), 0.0001);
		vec3 axis = (b - a) / span;
		vec3 apart = eye - a;
		float turn = dot(sight, axis);
		float open = 1.0 - turn * turn;
		float t = open > 0.00001 ? (turn * dot(axis, apart) - dot(sight, apart)) / open : 0.0;
		t = clamp(t, 0.0, far);
		float s = clamp(dot(eye + sight * t - a, axis), 0.0, span);
		t = clamp(dot(a + axis * s - eye, sight), 0.0, far);
		vec3 near = eye + sight * t;
		s = clamp(dot(near - a, axis), 0.0, span);
		float off = length(near - (a + axis * s));
		if (off < nearest) {
			nearest = off;
			found = walked + s;
		}
		walked += span;
		a = b;
	}
	float s = found;
	float y = s / max(walked, 0.0001);
	float wide = width * max(1.0 + widen * y, 0.02);
	float x = clamp(nearest / (wide * 0.5), 0.0, 1.0);
	vec4 look = texture(across_look, vec2(x, 0.5));
	float ends = smoothstep(0.0, max(soft_start, 0.0001), y) * smoothstep(0.0, max(soft_end, 0.0001), 1.0 - y);
	float drift = TIME * run;
	float along = s / max(pattern_size, 0.001);
	float mark = 1.0;
	if (pattern == 1) {
		float wisps = noise(vec2(along * 1.3 - drift * 2.2, x * 2.0 + seed)) * 0.6 + noise(vec2(along * 4.1 - drift * 5.0, seed + 7.3)) * 0.4;
		mark = mix(1.0, 0.45 + 1.1 * wisps, strength);
	} else if (pattern == 2) {
		float grain = noise(vec2(along * 5.0 - drift, seed * 3.0 + x * 1.5)) * 0.65 + noise(vec2(along * 13.0 - drift * 2.0, seed)) * 0.35;
		mark = mix(1.0, smoothstep(strength * 0.55, 1.0, grain + 0.35), strength);
	} else if (pattern == 3) {
		float gap = fract(along - drift);
		mark = 1.0 - strength * smoothstep(0.42, 0.5, gap) * (1.0 - smoothstep(0.92, 1.0, gap));
	}
	float beat = noise(vec2(TIME * 23.0, seed)) * 0.6 + noise(vec2(TIME * 7.0, seed + 3.1)) * 0.4;
	float shown = look.a * mark * ends * (1.0 - flicker * beat) * lit * (1.0 - step(1.0, x));
	ALBEDO = look.rgb * tint * shown * (body * shade + glow);
	ALPHA = clamp(shown * body, 0.0, 1.0);
}
