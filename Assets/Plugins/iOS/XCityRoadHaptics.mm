#import <UIKit/UIKit.h>
#import <dispatch/dispatch.h>

extern "C" void XCityRoadSnapHaptic()
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 10.0, *))
        {
            static UISelectionFeedbackGenerator *feedback = [[UISelectionFeedbackGenerator alloc] init];
            [feedback selectionChanged];
        }
    });
}
