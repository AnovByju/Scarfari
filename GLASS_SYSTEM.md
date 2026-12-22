# Scarfari glass and motion

The reference is Scarfari's existing toolbar and floating Sidekick panel: colors borrowed from the page palette, one rounded silhouette, one directional bevel, and a short highlight on focus or reveal. These are original Windows controls. The public Liquid Glass React and CustomLiquidGlass repositories were visual references, not dependencies. This does not use Apple's private renderer or claim pixel parity with Safari.

- Use LiquidMaterial.Tint and Rim for toolbar-style controls. Use LiquidMaterial.Paint for a larger floating surface or card. Pass ChromePalette from the surrounding chrome rather than introducing another tint. Keep the page content and thumbnail pixels unstyled.
- In Safari Glass mode, paint the Start Page wallpaper unchanged behind the toolbar and tab rail. Apply tint only to individual glass controls. Previous look keeps the toolbar veil and opaque tab backing.
- Use PopupMaterial for transient panels, including Search, Downloads and Start Page Edit. The host owns popup placement and keyboard behavior.
- Use GlassBackdrop only for the native Start Page. It is a small in-memory sample of Scarfari's own page, not a desktop frame or a live webpage capture. The renderer uses the regular site palette when there is no sample.
- Use GlassActionButton for compact actions over a glass panel. Normal WinForms keyboard, click, and focus behavior stays in place. The toolbar address field uses the same rim and focus sweep, with the native text box retained.
- Use GlassMotion for shared hover/press easing, anchored popup reveals and overview timing. Respect Windows reduced-motion and high-contrast settings. No effects run continuously at rest.

References: https://github.com/rdev/liquid-glass-react and https://github.com/kierajmumick/CustomLiquidGlass.
