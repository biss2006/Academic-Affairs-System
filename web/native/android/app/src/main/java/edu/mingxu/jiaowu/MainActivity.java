package edu.mingxu.jiaowu;

import android.content.Intent;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.view.View;

import androidx.activity.EdgeToEdge;
import androidx.core.graphics.Insets;
import androidx.core.view.ViewCompat;
import androidx.core.view.WindowInsetsCompat;

import com.getcapacitor.BridgeActivity;
import com.getcapacitor.JSObject;

import java.util.Arrays;
import java.util.HashSet;
import java.util.Set;

public class MainActivity extends BridgeActivity {
    private static final Set<String> SHORTCUT_ROUTES =
        new HashSet<>(Arrays.asList(
            "timetable",
            "exams",
            "attendance",
            "notifications"));

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        registerPlugin(NativeHomePlugin.class);
        super.onCreate(savedInstanceState);
        EdgeToEdge.enable(this);

        // Paint behind the transparent system bars and keep the web content inside them.
        View decor = getWindow().getDecorView();
        decor.setBackgroundColor(Color.rgb(21, 37, 80));
        int safeAreaTypes = WindowInsetsCompat.Type.systemBars() | WindowInsetsCompat.Type.displayCutout();
        int keyboardType = WindowInsetsCompat.Type.ime();
        ViewCompat.setOnApplyWindowInsetsListener(decor, (view, insets) -> {
            Insets safeArea = insets.getInsets(safeAreaTypes);
            int bottom = Math.max(safeArea.bottom, insets.getInsets(keyboardType).bottom);
            view.setPadding(safeArea.left, safeArea.top, safeArea.right, bottom);
            return new WindowInsetsCompat.Builder(insets)
                .setInsets(safeAreaTypes | keyboardType, Insets.NONE)
                .build();
        });
        ViewCompat.requestApplyInsets(decor);
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        setIntent(intent);
        dispatchShortcut(intent);
    }

    private void dispatchShortcut(Intent intent) {
        Uri data = intent == null ? null : intent.getData();
        if (data == null ||
            !"mingxu".equals(data.getScheme()) ||
            !"open".equals(data.getHost())) {
            return;
        }

        String route = data.getLastPathSegment();
        if (route == null || !SHORTCUT_ROUTES.contains(route)) {
            return;
        }

        NativeHomePlugin.savePendingRoute(this, route);
        if (bridge != null) {
            JSObject detail = new JSObject();
            detail.put("route", route);
            bridge.triggerWindowJSEvent("mingxuShortcut", detail.toString());
        }
    }
}
