#pragma once

// Measure in XAML logical pixels on the owning UI thread. The background is
// purely decorative: buttons, accessibility peers and input stay with Explorer.
namespace dock {
namespace composition = winrt::Windows::UI::Composition;
using winrt::Windows::Foundation::Numerics::float2;
using winrt::Windows::UI::Color;
using winrt::Windows::UI::Xaml::FrameworkElement;
using winrt::Windows::UI::Xaml::DependencyObject;
using winrt::Windows::UI::Xaml::Media::VisualTreeHelper;
using winrt::Windows::UI::Xaml::Shapes::Shape;

struct Span {
    float left = 0, right = 0;
    bool valid() const { return right > left; }
    void include(float x, float end) {
        if (!valid()) { left = x; right = end; }
        else { left = std::min(left, x); right = std::max(right, end); }
    }
    bool operator==(Span const&) const = default;
};

struct Dimensions {
    float height = 48, radius = 20;
    bool operator==(Dimensions const&) const = default;
};

struct Layout {
    Span widgets, apps, tray;
    float width = 0, height = 0;
    bool operator==(Layout const&) const = default;

    void visit(DependencyObject const& node, Shape const& origin, int depth, int& budget) {
        if (--budget < 0 || depth > 14) return;
        if (auto element = node.try_as<FrameworkElement>()) {
            if (element.Visibility() != winrt::Windows::UI::Xaml::Visibility::Visible ||
                element.Opacity() == 0) return;
            auto type = winrt::get_class_name(element);
            if (type == L"Taskbar.TaskbarBackground") return;
            Span* group = nullptr;
            if (type == L"Taskbar.AugmentedEntryPointButton") group = &widgets;
            else if (type == L"Taskbar.TaskListButton" || type == L"Taskbar.ExperienceToggleButton" ||
                     type == L"Taskbar.SearchBoxButton" || type == L"Taskbar.OverflowToggleButton")
                group = &apps;
            else if (type == L"SystemTray.SystemTrayFrame" || type == L"SystemTray.NormalButton" ||
                     type == L"SystemTray.OmniButton" || type == L"SystemTray.AccentButton")
                group = &tray;
            if (group) {
                float w = static_cast<float>(element.ActualWidth());
                float h = static_cast<float>(element.ActualHeight());
                if (w >= 2 && w < width && h >= 2) {
                    auto bounds = element.TransformToVisual(origin).TransformBounds({0,0,w,h});
                    if (bounds.X < width && bounds.X + bounds.Width > 0)
                        group->include(bounds.X, bounds.X + bounds.Width);
                }
                return;
            }
        }
        int count = VisualTreeHelper::GetChildrenCount(node);
        for (int i=0; i<count && budget>0; ++i)
            visit(VisualTreeHelper::GetChild(node,i),origin,depth+1,budget);
    }

    bool measure(FrameworkElement const& frame, Shape const& shape) {
        width = static_cast<float>(shape.ActualWidth());
        height = static_cast<float>(shape.ActualHeight());
        if (width < 120 || height < 24 || height > 160) return false;
        int budget = 400;
        visit(frame, shape, 0, budget);
        if (!apps.valid()) return false;
        // Leave a narrow desktop strip at the right edge. The invisible
        // Show Desktop target remains usable at its normal location.
        for (auto part : {&widgets, &apps, &tray}) {
            if (!part->valid()) continue;
            const float padding = part == &apps ? 12.f : 9.f;
            part->left = std::max(6.f, std::floor(part->left - padding));
            part->right = std::min(width - 6.f, std::ceil(part->right + padding));
        }
        // On narrow screens join neighbours instead of layering two tinted
        // surfaces over each other or cutting off an icon.
        for (auto side : {&widgets, &tray}) {
            if (side->valid() && side->left < apps.right + 5 && side->right > apps.left - 5) {
                apps.include(side->left, side->right);
                *side = {};
            }
        }
        return true;
    }
};

struct Island {
    composition::SpriteVisual panel{nullptr}, tint{nullptr};
    composition::CompositionRoundedRectangleGeometry clip{nullptr}, border{nullptr};
    composition::ShapeVisual rim{nullptr};
    composition::CompositionColorBrush highlight{nullptr};

    void create(composition::ContainerVisual const& parent,
                composition::CompositionColorBrush const& color) {
        auto c = parent.Compositor();
        panel = c.CreateSpriteVisual();
        clip = c.CreateRoundedRectangleGeometry();
        panel.Clip(c.CreateGeometricClip(clip));
        panel.Brush(c.CreateHostBackdropBrush());
        tint = c.CreateSpriteVisual();
        tint.RelativeSizeAdjustment({1,1});
        tint.Brush(color);
        panel.Children().InsertAtTop(tint);
        border = c.CreateRoundedRectangleGeometry();
        border.Offset({0.5f,0.5f});
        auto outline = c.CreateSpriteShape(border);
        highlight = c.CreateColorBrush();
        outline.StrokeBrush(highlight);
        outline.StrokeThickness(1.f);
        rim = c.CreateShapeVisual();
        rim.Shapes().Append(outline);
        panel.Children().InsertAtTop(rim);
        parent.Children().InsertAtTop(panel);
    }

    void place(composition::ContainerVisual const& parent, composition::CompositionColorBrush const& color,
               Span range, float frameHeight, Dimensions dims, bool dark, float transparency) {
        if (!range.valid()) {
            if (panel) panel.IsVisible(false);
            return;
        }
        if (!panel) create(parent,color);
        // Explorer keeps the XAML frame centered within the native window.
        // Grow equally above and below it, keeping the button centres fixed.
        float2 size{range.right - range.left, dims.height};
        float radius = std::min({size.x / 2, size.y / 2, dims.radius});
        panel.Offset({range.left,(frameHeight - size.y) / 2.f,0});
        panel.Size(size);
        clip.Size(size);
        clip.CornerRadius({radius,radius});
        rim.Size(size);
        border.Size({size.x - 1,size.y - 1});
        const float inner = std::max(0.f, radius - .5f);
        border.CornerRadius({inner,inner});
        highlight.Color(dark ? Color{85,255,255,255} : Color{170,255,255,255});
        float strength = 1.f - transparency;
        tint.Opacity(strength * strength);
        panel.Opacity(1.f - transparency * transparency);
        panel.IsVisible(true);
    }
};

struct Islands {
    composition::ContainerVisual layer{nullptr};
    Island widgets, apps, tray;
    Layout previous;
    Dimensions lastSize;
    float lastTransparency = -1;
    bool lastDark = false;

    bool update(FrameworkElement const& frame, Shape const& shape, composition::ContainerVisual const& parent,
                composition::CompositionColorBrush const& color, bool dark, float transparency, Dimensions dims) {
        Layout layout;
        if (!layout.measure(frame, shape)) return false;
        if (!layer) {
            layer = parent.Compositor().CreateContainerVisual();
            layer.RelativeSizeAdjustment({1,1});
            parent.Children().InsertAtTop(layer);
        }
        if (layout != previous || dims != lastSize || lastTransparency != transparency || lastDark != dark) {
            widgets.place(layer,color,layout.widgets,layout.height,dims,dark,transparency);
            apps.place(layer,color,layout.apps,layout.height,dims,dark,transparency);
            tray.place(layer,color,layout.tray,layout.height,dims,dark,transparency);
            lastSize = dims;
            previous = layout;
            lastTransparency = transparency;
            lastDark = dark;
        }
        layer.IsVisible(true);
        return true;
    }

    void hide() { if (layer) layer.IsVisible(false); }
};
}
