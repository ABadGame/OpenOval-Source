namespace OpenOval;

public enum LiveryStyle { Stripe, TwoTone, RacingStripes, Swoosh }

/// <summary>A paint scheme: a design, its three colours, and the car number painted on the doors and roof.</summary>
public readonly record struct LiveryDesign( LiveryStyle Style, Color Primary, Color Secondary, Color Accent, int? Number );

/// <summary>
/// Paints a livery texture for the stock car's "paint" UVs. The layout (from Tools/blender/build_stockcar.py) is four
/// views in one square: left side (top-left), right side (top-right), top (bottom-left), front | rear (bottom-right).
/// Everything is drawn in car space (metres), so stripes and numbers land where they should on the body;
/// a modder's PNG on the same template can replace this entirely.
/// </summary>
public static class LiveryPainter
{
	public const int Size = 1024;

	// UV v runs up the template (Blender convention); texture rows run down. shortcut: flip set by eye in-game.
	const bool FlipV = true;

	enum View { Left, Right, Top, Front, Rear }

	public static Texture Paint( LiveryDesign d )
	{
		var data = new byte[Size * Size * 4];
		for ( var py = 0; py < Size; py++ )
			for ( var px = 0; px < Size; px++ )
			{
				var u = (px + 0.5f) / Size;
				var v = (py + 0.5f) / Size;
				if ( FlipV ) v = 1f - v;
				var c = ColorAt( d, u, v );
				var i = (py * Size + px) * 4;
				data[i] = (byte)(c.r * 255); data[i + 1] = (byte)(c.g * 255); data[i + 2] = (byte)(c.b * 255); data[i + 3] = 255;
			}
		return Texture.Create( Size, Size ).WithData( data ).WithMips().Finish();
	}

	/// <summary>Invert the template mapping: which view a texel belongs to and where on the car it is.</summary>
	static Color ColorAt( LiveryDesign d, float u, float v )
	{
		// Matches livery_uv() in build_stockcar.py.
		if ( v >= 0.5f )
		{
			var z = (v - 0.5f) * 2f * 1.35f;
			return u < 0.5f
				? Side( d, View.Left, u * 2f * 5.2f - 2.6f, z )
				: Side( d, View.Right, (1f - (u - 0.5f) * 2f) * 5.2f - 2.6f, z );
		}
		if ( u < 0.5f )
			return Top( d, u * 2f * 5.2f - 2.6f, v * 2f * 2.1f - 1.05f );
		var zf = v * 2f * 1.35f;
		return u < 0.75f
			? End( d, View.Front, (u - 0.5f) * 4f * 2.1f - 1.05f, zf )
			: End( d, View.Rear, (1f - (u - 0.75f) * 4f) * 2.1f - 1.05f, zf );
	}

	static Color Side( LiveryDesign d, View view, float x, float z )
	{
		var c = d.Primary;
		switch ( d.Style )
		{
			case LiveryStyle.Stripe:
				if ( z > 0.56f && z < 0.68f ) c = d.Secondary;
				else if ( z > 0.70f && z < 0.73f ) c = d.Accent;
				break;
			case LiveryStyle.TwoTone:
				if ( z > 0.60f + 0.05f * x ) c = d.Secondary;
				else if ( z > 0.56f + 0.05f * x ) c = d.Accent;
				break;
			case LiveryStyle.RacingStripes:
				if ( z < 0.28f ) c = d.Secondary;
				break;
			case LiveryStyle.Swoosh:
				// A sweep that rises from the front wheel to the rear quarter.
				var t = Math.Clamp( (1.6f - x) / 4.0f, 0f, 1f );
				var lower = 0.18f + 0.55f * t * t;
				if ( z > lower && z < lower + 0.16f ) c = d.Secondary;
				else if ( z > lower + 0.16f && z < lower + 0.20f ) c = d.Accent;
				break;
		}

		// Door number, centred between the wheels. Read nose-to-tail on the left side, tail-to-nose on the right.
		if ( d.Number is { } n )
		{
			var along = view == View.Left ? -x : x;
			if ( NumberColor( d, n, along, z - 0.30f, height: 0.42f ) is { } nc ) c = nc;
		}
		return c;
	}

	static Color Top( LiveryDesign d, float x, float y )
	{
		var c = d.Primary;
		switch ( d.Style )
		{
			case LiveryStyle.TwoTone:
				c = d.Secondary;
				break;
			case LiveryStyle.RacingStripes:
				var ay = MathF.Abs( y );
				if ( ay > 0.10f && ay < 0.30f ) c = d.Secondary;
				else if ( ay > 0.30f && ay < 0.34f ) c = d.Accent;
				break;
		}

		// Roof number: on the roof between the pillars, readable from the right-hand side of the car (as on track TV).
		if ( d.Number is { } n && x > -0.62f && x < 0.18f )
			if ( NumberColor( d, n, x + 0.22f, y + 0.30f, height: 0.60f ) is { } nc ) c = nc;
		return c;
	}

	static Color End( LiveryDesign d, View view, float y, float z )
	{
		if ( d.Style == LiveryStyle.RacingStripes )
		{
			var ay = MathF.Abs( y );
			if ( ay > 0.10f && ay < 0.30f ) return d.Secondary;
		}
		return d.Style == LiveryStyle.TwoTone && z > 0.62f ? d.Secondary : d.Primary;
	}

	/// <summary>
	/// The number's colour if (along, up) - metres, centred along the reading direction, up from the number's
	/// baseline - is inside a digit (fill) or its outline; null otherwise.
	/// </summary>
	static Color? NumberColor( LiveryDesign d, int number, float along, float up, float height )
	{
		if ( up < -0.05f || up > height + 0.05f ) return null;
		var digits = number.ToString();
		var w = height * 0.55f;       // digit width
		var gap = height * 0.10f;
		var total = digits.Length * w + (digits.Length - 1) * gap;
		var start = -total / 2f;

		var fill = Luma( d.Primary ) > 0.55f ? new Color( 0.05f, 0.05f, 0.06f ) : Color.White;
		var outline = Luma( fill ) > 0.5f ? new Color( 0.05f, 0.05f, 0.06f ) : Color.White;

		for ( var k = 0; k < digits.Length; k++ )
		{
			var x0 = start + k * (w + gap);
			var t = up / height;
			var s = (along - x0) / w - (t - 0.5f) * 0.22f; // italic slant
			if ( s < -0.3f || s > 1.3f ) continue;
			var digit = digits[k] - '0';
			if ( InGlyph( digit, s, t, 0f ) ) return fill;
			if ( InGlyph( digit, s, t, 0.07f ) ) return outline;
		}
		return null;
	}

	// Seven-segment racing numerals: a top, b top-right, c bottom-right, d bottom, e bottom-left, f top-left, g middle.
	static readonly string[] Segments = { "abcdef", "bc", "abged", "abgcd", "fgbc", "afgcd", "afgedc", "abc", "abcdefg", "abcdfg" };

	static bool InGlyph( int digit, float x, float y, float grow )
	{
		const float T = 0.22f; // stroke thickness, fraction of the digit box
		foreach ( var seg in Segments[digit] )
		{
			var (x0, x1, y0, y1) = seg switch
			{
				'a' => (0f, 1f, 1f - T, 1f),
				'd' => (0f, 1f, 0f, T),
				'g' => (0f, 1f, 0.5f - T / 2f, 0.5f + T / 2f),
				'f' => (0f, T, 0.5f, 1f),
				'e' => (0f, T, 0f, 0.5f),
				'b' => (1f - T, 1f, 0.5f, 1f),
				_ => (1f - T, 1f, 0f, 0.5f), // c
			};
			if ( x >= x0 - grow && x <= x1 + grow && y >= y0 - grow && y <= y1 + grow ) return true;
		}
		return false;
	}

	static float Luma( Color c ) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
}
