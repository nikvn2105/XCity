#import <UIKit/UIKit.h>
#import <dispatch/dispatch.h>

extern "C" void XCityRoadSnapHaptic()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 10.0, *))
        {
            static UISelectionFeedbackGenerator *feedback = nil;
            if (feedback == nil)
            {
                feedback = [[UISelectionFeedbackGenerator alloc] init];
            }
            [feedback prepare];
            [feedback selectionChanged];
        }
    });
}

extern "C" void XCityBuildImpactHaptic()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 10.0, *))
        {
            static UIImpactFeedbackGenerator *feedback = nil;
            if (feedback == nil)
            {
                feedback = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
            }
            [feedback prepare];
            [feedback impactOccurred];
        }
    });
}

extern "C" void XCityBulldozeImpactHaptic()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 10.0, *))
        {
            static UIImpactFeedbackGenerator *feedback = nil;
            if (feedback == nil)
            {
                feedback = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
            }
            [feedback prepare];
            [feedback impactOccurred];
        }
    });
}

extern "C" void XCityMilestoneHaptic()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 10.0, *))
        {
            static UINotificationFeedbackGenerator *feedback = nil;
            if (feedback == nil)
            {
                feedback = [[UINotificationFeedbackGenerator alloc] init];
            }
            [feedback prepare];
            [feedback notificationOccurred:UINotificationFeedbackTypeSuccess];
        }
    });
}

extern "C" void XCityAlertHaptic()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 10.0, *))
        {
            static UINotificationFeedbackGenerator *feedback = nil;
            if (feedback == nil)
            {
                feedback = [[UINotificationFeedbackGenerator alloc] init];
            }
            [feedback prepare];
            [feedback notificationOccurred:UINotificationFeedbackTypeWarning];
        }
    });
}
