shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_premul_alpha, shadows_disabled;

uniform vec4 colour : source_color = vec4(0.29, 0.64, 1.0, 1.0);
uniform vec3 tint = vec3(1.0);
uniform int form = 0;
uniform float span = 1.0;
uniform float fill = 0.1;
uniform float rim = 0.8;
uniform float rim_width = 0.4;
uniform float fade = 0.0;
uniform float foot = -0.5;
uniform float tall = 1.0;
uniform int pattern = 0;
uniform float strength = 0.0;
uniform float pattern_size = 1.0;
uniform float pattern_speed = 1.0;
uniform float glow = 0.0;
uniform float lit = 1.0;
uniform float seed = 0.0;

varying vec3 world_at;
varying vec3 own_at;
varying vec4 each;

float hash(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

vec3 hash3(vec3 p) {
	return vec3(hash(p), hash(p + vec3(17.1, 3.7, 9.2)), hash(p + vec3(5.3, 41.9, 23.4)));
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
	own_at = VERTEX;
	each = COLOR;
}

float threads(vec3 p, float t, float slow) {
	float sheen = smoothstep(0.35, 0.85, noise(p * 0.8 + vec3(t * 0.22, 0.0, -t * 0.15)));
	float lines = pow(1.0 - abs(sin(slow * 9.0 + p.y * 2.2 - t * 1.3)), 7.0);
	float sweep = pow(1.0 - abs(sin(p.y * 1.7 + slow * 1.5 - t * 0.9)), 3.0);
	return lines * (0.3 + 0.7 * sheen) + 0.25 * sweep * sheen;
}

float cells(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	float first = 8.0;
	float second = 8.0;
	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			for (int z = -1; z <= 1; z++) {
				vec3 g = vec3(float(x), float(y), float(z));
				vec3 r = g + hash3(i + g) - f;
				float d = dot(r, r);
				if (d < first) {
					second = first;
					first = d;
				} else if (d < second) {
					second = d;
				}
			}
		}
	}
	return 1.0 - smoothstep(0.0, 0.14, sqrt(second) - sqrt(first));
}

void fragment() {
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	float across = 0.0;
	if (form == 1) {
		across = length(own_at.xz) * 2.0;
		if (across > 1.0) {
			discard;
		}
		facing = 1.0 - across;
	} else if (form == 2) {
		vec2 q = abs(own_at.xy) * 2.0;
		facing = 1.0 - max(q.x, q.y);
	}
	float edge = pow(1.0 - facing, mix(6.0, 0.8, rim_width));
	vec3 p = world_at / max(pattern_size, 0.001) + vec3(seed);
	float t = TIME * pattern_speed;
	float slow = noise(p * 1.4 + vec3(0.0, t * 0.3, t * 0.12));
	float climb = form == 1 ? across * span / max(pattern_size, 0.001) : p.y;
	float marks = 0.0;
	if (pattern == 1) {
		marks = threads(p, t, slow);
	} else if (pattern == 2) {
		marks = pow(1.0 - abs(sin(climb * 3.0 - t * 2.0)), 4.0);
	} else if (pattern == 3) {
		marks = cells(p * 1.6 + vec3(0.0, t * 0.15, 0.0));
	} else if (pattern == 4) {
		marks = smoothstep(0.35, 0.75, noise(p * 1.2 + vec3(0.0, t * 0.3, t * 0.2)) * 0.6 + noise(p * 2.7 - vec3(t * 0.25)) * 0.4);
	}
	float veil = fill * (0.75 + 0.5 * slow) + rim * edge + strength * marks * (0.45 + 0.55 * edge);
	if (form != 1) {
		veil *= mix(1.0, pow(1.0 - clamp((own_at.y - foot) / tall, 0.0, 1.0), 1.5), fade);
	}
	float shown = clamp(veil * colour.a * lit * each.a, 0.0, 1.0);
	ALBEDO = colour.rgb * tint * each.rgb * shown * (1.0 + glow);
	ALPHA = shown;
}
