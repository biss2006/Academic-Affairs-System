package edu.mingxu.jiaowu;

import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.Context;

public class ScheduleWidgetProvider extends AppWidgetProvider {
    @Override
    public void onUpdate(
        Context context,
        AppWidgetManager appWidgetManager,
        int[] appWidgetIds
    ) {
        WidgetRenderer.updateSchedule(context, appWidgetManager, appWidgetIds);
    }
}
